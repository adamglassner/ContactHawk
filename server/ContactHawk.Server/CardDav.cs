using System.Net;
using System.Text;
using System.Xml.Linq;
using ContactHawk.Models;
using ContactHawk.Services;
using ContactHawk.Sync;

namespace ContactHawk.Server;

/// <summary>
/// CardDAV (RFC 6352), so phones and other apps sync with the same address books: iPhone and Mac (Settings › Contacts ›
/// Accounts › Add CardDAV account), Android (DAVx⁵), Thunderbird and Evolution. Sign in with your ContactHawk Server
/// username and password. URLs:
/// <c>/dav/</c> (and <c>/.well-known/carddav</c>) → <c>/dav/principals/&lt;user&gt;/</c> → home <c>/dav/books/&lt;user&gt;/</c>
/// → one collection per address book <c>/dav/books/&lt;user&gt;/&lt;book&gt;/</c> → cards <c>&lt;id&gt;.vcf</c>.
/// Supports PROPFIND, REPORT (addressbook-multiget, addressbook-query, sync-collection), GET, PUT (with If-Match) and DELETE.
/// </summary>
public static class CardDav
{
    private static readonly XNamespace D = "DAV:";
    private static readonly XNamespace C = "urn:ietf:params:xml:ns:carddav";
    private static readonly XNamespace CS = "http://calendarserver.org/ns/";

    public static void Map(WebApplication app)
    {
        app.MapMethods("/.well-known/carddav", ["GET", "PROPFIND", "HEAD", "OPTIONS"], (HttpContext http) =>
        {
            http.Response.StatusCode = 301;
            http.Response.Headers.Location = "/dav/";
            return Task.CompletedTask;
        });
        app.MapMethods("/dav", ["GET", "PROPFIND", "REPORT", "PUT", "DELETE", "OPTIONS", "HEAD"], Handle);
        app.MapMethods("/dav/{**path}", ["GET", "PROPFIND", "REPORT", "PUT", "DELETE", "OPTIONS", "HEAD"], Handle);
    }

    private static async Task Handle(HttpContext http, Store store)
    {
        var res = http.Response;
        res.Headers["DAV"] = "1, 3, addressbook";
        if (http.Request.Method == "OPTIONS")
        {
            res.Headers.Allow = "OPTIONS, GET, HEAD, PUT, DELETE, PROPFIND, REPORT";
            res.StatusCode = 200;
            return;
        }
        var user = Authenticate(http, store);
        if (user == null)
        {
            res.StatusCode = 401;
            res.Headers.WWWAuthenticate = "Basic realm=\"ContactHawk Server\", charset=\"UTF-8\"";
            return;
        }
        if (!store.Running) { res.StatusCode = 503; return; }

        var parts = (http.Request.Path.Value ?? "/dav/").Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        // parts[0] == "dav"
        string method = http.Request.Method;
        XDocument? body = null;
        if (method is "PROPFIND" or "REPORT" && (http.Request.ContentLength ?? 1) > 0)
        {
            try { body = await XDocument.LoadAsync(http.Request.Body, LoadOptions.None, http.RequestAborted); }
            catch { /* an empty or broken body means "all props" */ }
        }

        if (parts.Length <= 1 || parts[1] == "principals")
        {
            if (method != "PROPFIND") { res.StatusCode = 405; return; }
            await Multi(res, [Principal(user, body)]);
            return;
        }
        if (parts[1] != "books" || parts.Length < 3) { res.StatusCode = 404; return; }
        if (!parts[2].Equals(user.Username, StringComparison.OrdinalIgnoreCase)) { res.StatusCode = 403; return; }

        if (parts.Length == 3)
        {
            if (method != "PROPFIND") { res.StatusCode = 405; return; }
            var list = new List<XElement> { Home(user, body) };
            if (Depth(http) > 0) list.AddRange(store.BooksFor(user.Id).Select(b => BookProps(user, b, store, body)));
            await Multi(res, list);
            return;
        }

        var book = store.Book(user.Id, parts[3]);
        if (book == null) { res.StatusCode = 404; return; }
        string bookHref = $"/dav/books/{Esc(user.Username)}/{book.Id}/";

        if (parts.Length == 4)
        {
            if (method == "PROPFIND")
            {
                var list = new List<XElement> { BookProps(user, book, store, body) };
                if (Depth(http) > 0)
                    list.AddRange(store.Records(book.Id, 0, Protocol.KindContact, includeDeleted: false).Select(r => CardResponse(bookHref, r, false, null)));
                await Multi(res, list);
            }
            else if (method == "REPORT") await Report(http, store, user, book, bookHref, body);
            else res.StatusCode = 405;
            return;
        }

        // A card: <id>.vcf
        string file = parts[4];
        string id = file.EndsWith(".vcf", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
        var rec = store.Record(book.Id, Protocol.KindContact, id);
        switch (method)
        {
            case "GET":
            case "HEAD":
                if (rec == null || rec.Deleted) { res.StatusCode = 404; return; }
                res.Headers.ETag = Etag(rec.Seq);
                res.ContentType = "text/vcard; charset=utf-8";
                if (method == "GET") await res.WriteAsync(CardText(rec, store, user));
                return;
            case "PUT":
            {
                if (!book.CanEdit) { res.StatusCode = 403; return; }
                string? ifMatch = http.Request.Headers.IfMatch;
                string? ifNoneMatch = http.Request.Headers.IfNoneMatch;
                bool exists = rec != null && !rec.Deleted;
                if (ifNoneMatch == "*" && exists) { res.StatusCode = 412; return; }
                if (!string.IsNullOrEmpty(ifMatch) && ifMatch != "*" && (!exists || ifMatch.Trim() != Etag(rec!.Seq))) { res.StatusCode = 412; return; }
                string text;
                using (var reader = new StreamReader(http.Request.Body, Encoding.UTF8)) text = await reader.ReadToEndAsync(http.RequestAborted);
                var cards = VCard.Read(text);
                if (cards.Count != 1) { res.StatusCode = 400; return; }
                var (incoming, groupNames) = cards[0];
                var old = exists ? Protocol.ReadContact(rec!.Data) : null;
                incoming.Id = id;
                incoming.Created = old?.Created ?? DateTime.UtcNow;
                incoming.Modified = DateTime.UtcNow;
                incoming.Deleted = null;
                incoming.Groups = GroupIds(store, user, groupNames, old);
                if (old != null && incoming.Photo == null && !text.Contains("PHOTO", StringComparison.OrdinalIgnoreCase)) incoming.Photo = old.Photo;
                long seq = store.Put(book.Id, Protocol.KindContact, id, long.MaxValue, incoming.Modified, false, Protocol.ContactData(incoming))!.Value;
                res.Headers.ETag = Etag(seq);
                res.StatusCode = exists ? 204 : 201;
                return;
            }
            case "DELETE":
                if (!book.CanEdit) { res.StatusCode = 403; return; }
                if (rec == null || rec.Deleted) { res.StatusCode = 404; return; }
                string? match = http.Request.Headers.IfMatch;
                if (!string.IsNullOrEmpty(match) && match != "*" && match.Trim() != Etag(rec.Seq)) { res.StatusCode = 412; return; }
                store.Put(book.Id, Protocol.KindContact, id, long.MaxValue, DateTime.UtcNow, true, null);
                res.StatusCode = 204;
                return;
            default:
                res.StatusCode = 405;
                return;
        }
    }

    private static User? Authenticate(HttpContext http, Store store)
    {
        string? auth = http.Request.Headers.Authorization;
        if (auth == null || !auth.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            string decoded = Encoding.UTF8.GetString(Convert.FromBase64String(auth[6..].Trim()));
            int colon = decoded.IndexOf(':');
            if (colon <= 0) return null;
            return store.CheckLogin(decoded[..colon], decoded[(colon + 1)..]);
        }
        catch (ApiProblem) { return null; }
        catch (FormatException) { return null; }
    }

    private static int Depth(HttpContext http) => http.Request.Headers["Depth"].ToString() switch { "0" => 0, "1" => 1, _ => 1 };

    private static string Esc(string s) => Uri.EscapeDataString(s);
    public static string Etag(long seq) => $"\"{seq}\"";

    /// <summary>Group names on a card → this person's group ids (new names become new groups in their own book).</summary>
    private static List<string> GroupIds(Store store, User user, List<string> names, Contact? old)
    {
        string personal = store.PersonalBook(user.Id);
        var groups = store.Records(personal, 0, Protocol.KindGroup, includeDeleted: false).Select(r => Protocol.ReadGroup(r.Data)).Where(g => g != null).ToList();
        var ids = new List<string>();
        foreach (var name in names)
        {
            var g = groups.FirstOrDefault(x => x!.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (g == null)
            {
                g = new ContactGroup { Name = name, Modified = DateTime.UtcNow };
                store.Put(personal, Protocol.KindGroup, g.Id, long.MaxValue, g.Modified, false, Protocol.GroupData(g));
                groups.Add(g);
            }
            if (!g!.IsSmart) ids.Add(g.Id);
        }
        // Keep groups this card can't show (from another person's book)
        if (old != null) ids.AddRange(old.Groups.Where(id => !groups.Any(g => g!.Id == id)));
        return ids.Distinct().ToList();
    }

    private static string CardText(Store.Rec rec, Store store, User user)
    {
        var c = Protocol.ReadContact(rec.Data) ?? new Contact();
        c.Id = rec.Id;
        string personal = store.PersonalBook(user.Id);
        var names = store.Records(personal, 0, Protocol.KindGroup, includeDeleted: false).Select(r => Protocol.ReadGroup(r.Data)).Where(g => g != null).ToDictionary(g => g!.Id, g => g!.Name);
        return VCard.Write(c, gid => names.TryGetValue(gid, out var n) ? n : null);
    }

    // ----- XML -----

    private static async Task Multi(HttpResponse res, IEnumerable<XElement> responses)
    {
        var doc = new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XElement(D + "multistatus", new XAttribute(XNamespace.Xmlns + "d", D), new XAttribute(XNamespace.Xmlns + "card", C), new XAttribute(XNamespace.Xmlns + "cs", CS), responses));
        res.StatusCode = 207;
        res.ContentType = "application/xml; charset=utf-8";
        await res.WriteAsync(doc.Declaration + "\n" + doc.Root!.ToString(SaveOptions.DisableFormatting));
    }

    /// <summary>The props asked for (null = all we have): found ones in a 200 propstat, the rest in a 404.</summary>
    private static XElement Response(string href, IDictionary<XName, object?> have, XDocument? body)
    {
        var asked = body?.Root?.Element(D + "prop")?.Elements().Select(e => e.Name).ToList();
        bool all = asked == null || body?.Root?.Element(D + "allprop") != null;
        var found = new XElement(D + "prop");
        var missing = new XElement(D + "prop");
        foreach (var name in all ? have.Keys.ToList() : asked!)
        {
            if (have.TryGetValue(name, out var v)) found.Add(new XElement(name, v));
            else missing.Add(new XElement(name));
        }
        var r = new XElement(D + "response", new XElement(D + "href", href));
        if (found.HasElements) r.Add(new XElement(D + "propstat", found, new XElement(D + "status", "HTTP/1.1 200 OK")));
        if (missing.HasElements) r.Add(new XElement(D + "propstat", missing, new XElement(D + "status", "HTTP/1.1 404 Not Found")));
        return r;
    }

    private static XElement Href(string href) => new(D + "href", href);

    private static XElement Principal(User u, XDocument? body)
    {
        string me = $"/dav/principals/{Esc(u.Username)}/";
        return Response(me, new Dictionary<XName, object?>
        {
            [D + "resourcetype"] = new object[] { new XElement(D + "collection"), new XElement(D + "principal") },
            [D + "displayname"] = u.Username,
            [D + "current-user-principal"] = Href(me),
            [D + "principal-URL"] = Href(me),
            [C + "addressbook-home-set"] = Href($"/dav/books/{Esc(u.Username)}/"),
        }, body);
    }

    private static XElement Home(User u, XDocument? body)
    {
        string home = $"/dav/books/{Esc(u.Username)}/";
        return Response(home, new Dictionary<XName, object?>
        {
            [D + "resourcetype"] = new XElement(D + "collection"),
            [D + "displayname"] = "Address books",
            [D + "current-user-principal"] = Href($"/dav/principals/{Esc(u.Username)}/"),
        }, body);
    }

    private static XElement BookProps(User u, Store.BookRow b, Store store, XDocument? body)
    {
        long seq = store.BookSeq(b.Id);
        var privileges = new List<XElement> { new(D + "privilege", new XElement(D + "read")) };
        if (b.CanEdit) privileges.Add(new XElement(D + "privilege", new XElement(D + "write")));
        return Response($"/dav/books/{Esc(u.Username)}/{b.Id}/", new Dictionary<XName, object?>
        {
            [D + "resourcetype"] = new object[] { new XElement(D + "collection"), new XElement(C + "addressbook") },
            [D + "displayname"] = b.OwnerId == u.Id ? "My contacts" : b.Name,
            [CS + "getctag"] = seq.ToString(),
            [D + "sync-token"] = SyncToken(seq),
            [D + "current-user-principal"] = Href($"/dav/principals/{Esc(u.Username)}/"),
            [D + "current-user-privilege-set"] = privileges,
            [D + "supported-report-set"] = new object[]
            {
                new XElement(D + "supported-report", new XElement(D + "report", new XElement(C + "addressbook-multiget"))),
                new XElement(D + "supported-report", new XElement(D + "report", new XElement(C + "addressbook-query"))),
                new XElement(D + "supported-report", new XElement(D + "report", new XElement(D + "sync-collection"))),
            },
            [C + "supported-address-data"] = new XElement(C + "address-data-type", new XAttribute("content-type", "text/vcard"), new XAttribute("version", "3.0")),
            [C + "max-resource-size"] = (8 * 1024 * 1024).ToString(),
        }, body);
    }

    private static string SyncToken(long seq) => $"https://contacthawk.local/sync/{seq}";

    private static XElement CardResponse(string bookHref, Store.Rec r, bool withData, Func<Store.Rec, string>? data, XDocument? body = null)
    {
        string href = bookHref + Esc(r.Id) + ".vcf";
        if (r.Deleted) return new XElement(D + "response", Href(href), new XElement(D + "status", "HTTP/1.1 404 Not Found"));
        var have = new Dictionary<XName, object?>
        {
            [D + "getetag"] = Etag(r.Seq),
            [D + "getcontenttype"] = "text/vcard; charset=utf-8",
            [D + "resourcetype"] = null,
        };
        if (withData && data != null) have[C + "address-data"] = data(r);
        var props = body?.Root?.Element(D + "prop");
        return Response(href, have, props != null ? new XDocument(new XElement(D + "propfind", new XElement(props))) : null);
    }

    private static async Task Report(HttpContext http, Store store, User user, Store.BookRow book, string bookHref, XDocument? body)
    {
        var root = body?.Root;
        bool wantData = root?.Element(D + "prop")?.Element(C + "address-data") != null;
        string Data(Store.Rec r) => CardText(r, store, user);
        if (root?.Name == C + "addressbook-multiget")
        {
            var list = new List<XElement>();
            foreach (var h in root.Elements(D + "href").Select(e => e.Value))
            {
                string id = Uri.UnescapeDataString(h.TrimEnd('/').Split('/').Last());
                if (id.EndsWith(".vcf", StringComparison.OrdinalIgnoreCase)) id = id[..^4];
                var rec = store.Record(book.Id, Protocol.KindContact, id);
                list.Add(rec == null || rec.Deleted
                    ? new XElement(D + "response", Href(h), new XElement(D + "status", "HTTP/1.1 404 Not Found"))
                    : CardResponse(bookHref, rec, wantData, Data, body));
            }
            await Multi(http.Response, list);
        }
        else if (root?.Name == D + "sync-collection")
        {
            string token = root.Element(D + "sync-token")?.Value ?? "";
            long since = long.TryParse(token.Split('/').Last(), out long s) ? s : 0;
            long now = store.BookSeq(book.Id);
            var recs = store.Records(book.Id, since, Protocol.KindContact, includeDeleted: since > 0);
            var list = recs.Select(r => CardResponse(bookHref, r, wantData, Data, body)).ToList();
            var doc = new XDocument(new XDeclaration("1.0", "utf-8", null),
                new XElement(D + "multistatus", new XAttribute(XNamespace.Xmlns + "d", D), new XAttribute(XNamespace.Xmlns + "card", C), list, new XElement(D + "sync-token", SyncToken(now))));
            http.Response.StatusCode = 207;
            http.Response.ContentType = "application/xml; charset=utf-8";
            await http.Response.WriteAsync(doc.Declaration + "\n" + doc.Root!.ToString(SaveOptions.DisableFormatting));
        }
        else
        {
            // addressbook-query (filters are ignored: everything is returned, which clients accept)
            var recs = store.Records(book.Id, 0, Protocol.KindContact, includeDeleted: false);
            await Multi(http.Response, recs.Select(r => CardResponse(bookHref, r, wantData, Data, body)));
        }
    }
}
