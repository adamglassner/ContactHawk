using System.Net;
using System.Net.Http.Json;
using System.Text;
using ContactHawk.Models;
using ContactHawk.Sync;

namespace ContactHawk.Server;

/// <summary><c>ContactHawkServer --self-test</c>: runs the server on a spare port with a throwaway data folder and
/// checks setup, accounts, sync (including conflicts, deletes and shared books), devices, pausing, CardDAV and the
/// web panel. Prints PASS/FAIL lines; the exit code is the number of failures.</summary>
public static class ServerSelfTest
{
    private static int _failures;
    private static string _base = "";

    private static async Task Check(string what, Func<Task> test)
    {
        try { await test(); Console.WriteLine($"PASS  {what}"); }
        catch (Exception ex)
        {
            _failures++;
            Console.WriteLine($"FAIL  {what}: {ex.Message}");
            // Shows up as an annotation on GitHub Actions
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
                Console.WriteLine($"::error::Server self-test FAIL {what}: {ex.Message.Replace("\r", " ").Replace("\n", " ")[..Math.Min(ex.Message.Length, 900)]}");
        }
    }

    private static void Expect(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static HttpClient Client(CookieContainer? cookies = null)
    {
        var handler = new HttpClientHandler { CookieContainer = cookies ?? new CookieContainer(), AllowAutoRedirect = false };
        return new HttpClient(handler) { BaseAddress = new Uri(_base), Timeout = TimeSpan.FromSeconds(30) };
    }

    private static HttpRequestMessage Admin(HttpMethod m, string url, object? body = null)
    {
        var r = new HttpRequestMessage(m, url);
        r.Headers.Add("X-ContactHawk", "admin");
        if (body != null) r.Content = JsonContent.Create(body);
        return r;
    }

    private static async Task<T> Json<T>(HttpResponseMessage r)
    {
        if (!r.IsSuccessStatusCode) throw new Exception($"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<T>(Protocol.Json))!;
    }

    private static HttpClient Device(string token)
    {
        var c = Client();
        c.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    private static async Task<SyncResponse> Sync(HttpClient device, long cursor, params SyncRecord[] changes) =>
        await Json<SyncResponse>(await device.PostAsJsonAsync("/api/v1/sync", new SyncRequest(cursor, [.. changes]), Protocol.Json));

    private static SyncRecord ContactRecord(string book, Contact c, long baseRev = 0, bool deleted = false) =>
        new(book, Protocol.KindContact, c.Id, 0, baseRev, deleted, c.Modified, deleted ? null : Protocol.ContactData(c));

    private static HttpRequestMessage Dav(string method, string url, string user, string password, string? body = null, string? depth = null)
    {
        var r = new HttpRequestMessage(new HttpMethod(method), url);
        r.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
        if (depth != null) r.Headers.Add("Depth", depth);
        if (body != null) r.Content = new StringContent(body, Encoding.UTF8, method == "PUT" ? "text/vcard" : "application/xml");
        return r;
    }

    public static async Task<int> RunAsync(string baseUrl)
    {
        _base = baseUrl;
        Console.WriteLine($"ContactHawk Server {ServerState.Version} self-test");
        var cookies = new CookieContainer();
        using var panel = Client(cookies);
        string aliceToken = "", aliceToken2 = "", bobToken = "", alicePersonal = "", familyBook = "";
        long aliceId = 0, bobId = 0;
        var maya = new Contact { Id = "maya", First = "Maya", Last = "Chen", Phones = [new("Mobile", "(614) 555-0130")], Emails = [new("Personal", "maya.chen@example.com")], Birthday = new DateTime(1990, 1, 19), Modified = DateTime.UtcNow.AddMinutes(-10) };

        await Check("info and setup", async () =>
        {
            var info = await Json<ServerInfo>(await panel.GetAsync("/api/v1/info"));
            Expect(info.NeedsSetup && info.Protocol == Protocol.Version && info.App == "ContactHawk Server", "info");
            Expect((await panel.PostAsJsonAsync("/admin/api/setup", new { username = "admin", password = "admin-password-1" })).StatusCode == HttpStatusCode.BadRequest, "setup without the X-ContactHawk header");
            Expect((await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/setup", new { username = "admin", password = "short" }))).StatusCode == HttpStatusCode.BadRequest, "weak password");
            Expect((await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/setup", new { username = "admin", password = "admin-password-1" }))).IsSuccessStatusCode, "setup");
            Expect((await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/setup", new { username = "x", password = "admin-password-2" }))).StatusCode == HttpStatusCode.Conflict, "second setup");
            var status = await Json<JsonDoc>(await panel.GetAsync("/admin/api/status"));
            Expect(status.SignedIn && status.Username == "admin" && !status.NeedsSetup, "signed in after setup");
            string html = await panel.GetStringAsync("/");
            Expect(html.Contains("ContactHawk Server"), "web panel page");
        });

        await Check("accounts", async () =>
        {
            aliceId = (await Json<IdDoc>(await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/users", new { username = "alice", password = "alice-password-1", admin = false })))).Id;
            bobId = (await Json<IdDoc>(await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/users", new { username = "bob", password = "bob-password-1", admin = false })))).Id;
            Expect((await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/users", new { username = "ALICE", password = "alice-password-1" }))).StatusCode == HttpStatusCode.Conflict, "usernames ignore case");
            using var anon = Client();
            Expect((await anon.GetAsync("/admin/api/users")).StatusCode == HttpStatusCode.Unauthorized, "the panel API needs a sign-in");
            var login = await anon.PostAsJsonAsync("/admin/api/login", new { username = "alice", password = "alice-password-1" });
            Expect(login.StatusCode == HttpStatusCode.BadRequest, "panel sign-in needs the header");
            Expect((await anon.SendAsync(Admin(HttpMethod.Post, "/admin/api/login", new { username = "alice", password = "alice-password-1" }))).StatusCode == HttpStatusCode.Forbidden, "non-admins can't use the panel");
        });

        await Check("signing in devices", async () =>
        {
            using var anon = Client();
            Expect((await anon.PostAsJsonAsync("/api/v1/login", new LoginRequest("alice", "nope-nope-nope", "PC", "Windows", "0.5.0"))).StatusCode == HttpStatusCode.Unauthorized, "wrong password");
            var a = await Json<LoginResponse>(await anon.PostAsJsonAsync("/api/v1/login", new LoginRequest("alice", "alice-password-1", "Alice's PC", "Windows", "0.5.0")));
            var a2 = await Json<LoginResponse>(await anon.PostAsJsonAsync("/api/v1/login", new LoginRequest("Alice", "alice-password-1", "Alice's laptop", "Windows", "0.5.0")));
            var b = await Json<LoginResponse>(await anon.PostAsJsonAsync("/api/v1/login", new LoginRequest("bob", "bob-password-1", "Bob's PC", "Windows", "0.5.0")));
            aliceToken = a.Token; aliceToken2 = a2.Token; bobToken = b.Token;
            Expect(a.Username == "alice" && !a.IsAdmin && a.Token.Length > 30, "login response");
            Expect((await anon.PostAsJsonAsync("/api/v1/sync", new SyncRequest(0, []))).StatusCode == HttpStatusCode.Unauthorized, "sync needs a token");
        });

        await Check("sync between two devices", async () =>
        {
            using var pc = Device(aliceToken);
            using var laptop = Device(aliceToken2);
            var first = await Sync(pc, 0);
            Expect(first.Books.Count == 1 && first.Books[0].Personal && first.Records.Count == 0, "a new account has one empty book");
            alicePersonal = first.Books[0].Id;
            var pushed = await Sync(pc, first.Cursor, ContactRecord(alicePersonal, maya));
            var mine = pushed.Records.Single(r => r.Id == "maya");
            Expect(mine.Rev > 0 && pushed.Conflicts.Count == 0, "accepted with a revision");
            var other = await Sync(laptop, 0);
            var got = Protocol.ReadContact(other.Records.Single(r => r.Id == "maya").Data)!;
            Expect(got.FullName == "Maya Chen" && got.Phones[0].Value == "(614) 555-0130" && got.Birthday == new DateTime(1990, 1, 19), "the other device got Maya");

            // Laptop edits (newer); the PC's older edit based on the old revision loses.
            var laptopEdit = got.Clone(); laptopEdit.Nickname = "May"; laptopEdit.Modified = DateTime.UtcNow;
            var r1 = await Sync(laptop, other.Cursor, ContactRecord(alicePersonal, laptopEdit, mine.Rev));
            Expect(r1.Conflicts.Count == 0, "laptop edit");
            var pcEdit = maya.Clone(); pcEdit.Nickname = "Mimi"; pcEdit.Modified = DateTime.UtcNow.AddMinutes(-5);
            var r2 = await Sync(pc, pushed.Cursor, ContactRecord(alicePersonal, pcEdit, mine.Rev));
            Expect(r2.Conflicts.SequenceEqual(new[] { "maya" }), "older edit is a conflict");
            Expect(Protocol.ReadContact(r2.Records.Last(r => r.Id == "maya").Data)!.Nickname == "May", "the conflict sends back the newer version");

            var del = await Sync(laptop, r1.Cursor, ContactRecord(alicePersonal, laptopEdit, r1.Records.Last(r => r.Id == "maya").Rev, deleted: true));
            var seen = await Sync(pc, r2.Cursor);
            Expect(seen.Records.Single(r => r.Id == "maya").Deleted && seen.Records.Single(r => r.Id == "maya").Data == null, "delete reaches the other device");
            var group = new ContactGroup { Name = "Book club" };
            var g = await Sync(pc, seen.Cursor, new SyncRecord(alicePersonal, Protocol.KindGroup, group.Id, 0, 0, false, DateTime.UtcNow, Protocol.GroupData(group)));
            Expect(Protocol.ReadGroup(g.Records.Single(r => r.Kind == Protocol.KindGroup).Data)!.Name == "Book club", "groups sync");
        });

        await Check("shared address books", async () =>
        {
            familyBook = (await Json<IdDoc2>(await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/books", new { name = "Family" })))).Id;
            Expect((await panel.SendAsync(Admin(HttpMethod.Post, $"/admin/api/books/{familyBook}/members", new { userId = aliceId, member = true, canEdit = true }))).IsSuccessStatusCode, "add alice");
            using var alice = Device(aliceToken);
            using var bob = Device(bobToken);
            var a = await Sync(alice, 0);
            Expect(a.Books.Any(b => b.Id == familyBook && !b.Personal && b.CanEdit && b.Name == "Family"), "alice sees Family");
            var grandma = new Contact { Id = "grandma", First = "Rose", Last = "Ellis", Phones = [new("Home", "330-555-0111")] };
            await Sync(alice, a.Cursor, ContactRecord(familyBook, grandma));
            var b0 = await Sync(bob, 0);
            Expect(b0.Books.All(b => b.Id != familyBook) && b0.Records.All(r => r.Book != familyBook), "bob isn't a member yet");
            await panel.SendAsync(Admin(HttpMethod.Post, $"/admin/api/books/{familyBook}/members", new { userId = bobId, member = true, canEdit = false }));
            var b1 = await Sync(bob, b0.Cursor);
            Expect(b1.Records.Any(r => r.Id == "grandma" && r.Book == familyBook), "joining a book brings its contacts, even old ones");
            var edit = grandma.Clone(); edit.Nickname = "Gran"; edit.Modified = DateTime.UtcNow;
            var b2 = await Sync(bob, b1.Cursor, ContactRecord(familyBook, edit, b1.Records.Single(r => r.Id == "grandma").Rev));
            Expect(b2.Conflicts.Contains("grandma"), "view-only members can't edit");
            var b3 = await Sync(bob, b2.Cursor, ContactRecord(alicePersonal, edit));
            Expect(b3.Records.All(r => r.Book != alicePersonal), "nobody can write to someone else's book");
            await panel.SendAsync(Admin(HttpMethod.Post, $"/admin/api/books/{familyBook}/members", new { userId = bobId, member = false }));
            var b4 = await Sync(bob, b3.Cursor);
            Expect(b4.Books.All(b => b.Id != familyBook), "removed from the book");
        });

        await Check("CardDAV", async () =>
        {
            using var dav = Client();
            var noAuth = await dav.SendAsync(new HttpRequestMessage(new HttpMethod("PROPFIND"), "/dav/"));
            Expect(noAuth.StatusCode == HttpStatusCode.Unauthorized && noAuth.Headers.WwwAuthenticate.Any(), "asks for a password");
            var wk = await dav.SendAsync(Dav("PROPFIND", "/.well-known/carddav", "alice", "alice-password-1"));
            Expect(wk.StatusCode == HttpStatusCode.MovedPermanently && wk.Headers.Location?.ToString() == "/dav/", "well-known redirect");
            string root = await (await dav.SendAsync(Dav("PROPFIND", "/dav/", "alice", "alice-password-1", "<propfind xmlns=\"DAV:\"><prop><current-user-principal/></prop></propfind>", "0"))).Content.ReadAsStringAsync();
            Expect(root.Contains("/dav/principals/alice/"), root);
            string principal = await (await dav.SendAsync(Dav("PROPFIND", "/dav/principals/alice/", "alice", "alice-password-1", "<propfind xmlns=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:carddav\"><prop><c:addressbook-home-set/></prop></propfind>", "0"))).Content.ReadAsStringAsync();
            Expect(principal.Contains("/dav/books/alice/"), principal);
            string home = await (await dav.SendAsync(Dav("PROPFIND", "/dav/books/alice/", "alice", "alice-password-1", null, "1"))).Content.ReadAsStringAsync();
            Expect(home.Contains($"/dav/books/alice/{alicePersonal}/") && home.Contains($"/dav/books/alice/{familyBook}/") && home.Contains("addressbook"), "address books listed");
            Expect((await dav.SendAsync(Dav("PROPFIND", "/dav/books/bob/", "alice", "alice-password-1", null, "1"))).StatusCode == HttpStatusCode.Forbidden, "can't list someone else's");

            string bookUrl = $"/dav/books/alice/{alicePersonal}/";
            const string card = "BEGIN:VCARD\r\nVERSION:3.0\r\nN:Okafor;Aisha;;;\r\nFN:Aisha Okafor\r\nTEL;TYPE=CELL:(614) 555-0132\r\nEMAIL:aisha.okafor@example.com\r\nCATEGORIES:Book club,Runners\r\nEND:VCARD\r\n";
            var put = await dav.SendAsync(Dav("PUT", bookUrl + "aisha-phone.vcf", "alice", "alice-password-1", card));
            Expect(put.StatusCode == HttpStatusCode.Created && put.Headers.ETag != null, $"PUT: {(int)put.StatusCode}");
            string etag = put.Headers.ETag!.Tag;
            var get = await dav.SendAsync(Dav("GET", bookUrl + "aisha-phone.vcf", "alice", "alice-password-1"));
            string vcf = await get.Content.ReadAsStringAsync();
            Expect(vcf.Contains("FN:Aisha Okafor") && vcf.Contains("(614) 555-0132") && vcf.Contains("Book club") && vcf.Contains("Runners"), vcf);
            using var alice = Device(aliceToken);
            var s = await Sync(alice, 0);
            var aisha = Protocol.ReadContact(s.Records.Single(r => r.Id == "aisha-phone").Data)!;
            var groups = s.Records.Where(r => r.Kind == Protocol.KindGroup && !r.Deleted).Select(r => Protocol.ReadGroup(r.Data)!).ToList();
            Expect(aisha.Groups.Count == 2 && groups.Count(g => g.Name == "Book club") == 1 && groups.Any(g => g.Name == "Runners"), "card from CardDAV arrives in the app, with its groups (no duplicate Book club)");
            Expect((await dav.SendAsync(Dav("PUT", bookUrl + "aisha-phone.vcf", "alice", "alice-password-1", card).Also(r => r.Headers.TryAddWithoutValidation("If-Match", "\"1\"")))).StatusCode == HttpStatusCode.PreconditionFailed, "If-Match");
            Expect((await dav.SendAsync(Dav("PUT", bookUrl + "aisha-phone.vcf", "alice", "alice-password-1", card).Also(r => r.Headers.TryAddWithoutValidation("If-Match", etag)))).StatusCode == HttpStatusCode.NoContent, "update with the right ETag");

            string list = await (await dav.SendAsync(Dav("PROPFIND", bookUrl, "alice", "alice-password-1", "<propfind xmlns=\"DAV:\"><prop><getetag/></prop></propfind>", "1"))).Content.ReadAsStringAsync();
            Expect(list.Contains("aisha-phone.vcf") && !list.Contains("maya.vcf"), "cards listed (deleted ones aren't)");
            string multiget = await (await dav.SendAsync(Dav("REPORT", bookUrl, "alice", "alice-password-1",
                $"<c:addressbook-multiget xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:carddav\"><d:prop><d:getetag/><c:address-data/></d:prop><d:href>{bookUrl}aisha-phone.vcf</d:href><d:href>{bookUrl}nobody.vcf</d:href></c:addressbook-multiget>", "1"))).Content.ReadAsStringAsync();
            Expect(multiget.Contains("Aisha Okafor") && multiget.Contains("404"), "multiget");
            string sync0 = await (await dav.SendAsync(Dav("REPORT", bookUrl, "alice", "alice-password-1", "<d:sync-collection xmlns:d=\"DAV:\"><d:sync-token/><d:prop><d:getetag/></d:prop></d:sync-collection>"))).Content.ReadAsStringAsync();
            string token = System.Text.RegularExpressions.Regex.Match(sync0, "<d:sync-token>([^<]+)</d:sync-token>").Groups[1].Value;
            Expect(token.Length > 0 && sync0.Contains("aisha-phone.vcf"), "sync-collection");
            Expect((await dav.SendAsync(Dav("DELETE", bookUrl + "aisha-phone.vcf", "alice", "alice-password-1"))).StatusCode == HttpStatusCode.NoContent, "DELETE");
            string sync1 = await (await dav.SendAsync(Dav("REPORT", bookUrl, "alice", "alice-password-1", $"<d:sync-collection xmlns:d=\"DAV:\"><d:sync-token>{token}</d:sync-token><d:prop><d:getetag/></d:prop></d:sync-collection>"))).Content.ReadAsStringAsync();
            Expect(sync1.Contains("aisha-phone.vcf") && sync1.Contains("404"), "sync-collection reports the delete");
            Expect((await dav.SendAsync(Dav("GET", bookUrl + "aisha-phone.vcf", "alice", "alice-password-1"))).StatusCode == HttpStatusCode.NotFound, "gone");
        });

        await Check("devices, passwords and pausing", async () =>
        {
            using var pc = Device(aliceToken);
            var devices = await Json<List<DeviceInfo>>(await pc.GetAsync("/api/v1/devices"));
            Expect(devices.Count == 2 && devices.Count(d => d.ThisDevice) == 1, $"{devices.Count} devices");
            var laptop = devices.Single(d => !d.ThisDevice);
            Expect((await pc.DeleteAsync($"/api/v1/devices/{laptop.Id}")).StatusCode == HttpStatusCode.NoContent, "sign out the laptop");
            using var gone = Device(aliceToken2);
            Expect((await gone.PostAsJsonAsync("/api/v1/sync", new SyncRequest(0, []), Protocol.Json)).StatusCode == HttpStatusCode.Unauthorized, "the laptop is signed out");
            Expect((await pc.PostAsJsonAsync("/api/v1/password", new PasswordChange("wrong-password", "alice-password-2"))).StatusCode == HttpStatusCode.BadRequest, "old password checked");
            Expect((await pc.PostAsJsonAsync("/api/v1/password", new PasswordChange("alice-password-1", "alice-password-2"))).IsSuccessStatusCode, "password changed");
            using var anon = Client();
            Expect((await anon.PostAsJsonAsync("/api/v1/login", new LoginRequest("alice", "alice-password-2", "PC", "Windows", "0.5.0"))).IsSuccessStatusCode, "new password works");
            await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/running", new { running = false }));
            Expect((await pc.PostAsJsonAsync("/api/v1/sync", new SyncRequest(0, []), Protocol.Json)).StatusCode == HttpStatusCode.ServiceUnavailable, "paused");
            await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/running", new { running = true }));
            Expect((await pc.PostAsJsonAsync("/api/v1/sync", new SyncRequest(0, []), Protocol.Json)).IsSuccessStatusCode, "running again");
            await panel.SendAsync(Admin(HttpMethod.Post, $"/admin/api/users/{bobId}", new { disabled = true }));
            Expect((await anon.PostAsJsonAsync("/api/v1/login", new LoginRequest("bob", "bob-password-1", "PC", "Windows", "0.5.0"))).StatusCode == HttpStatusCode.Unauthorized, "turned-off accounts can't sign in");
            using var bob = Device(bobToken);
            Expect((await bob.PostAsJsonAsync("/api/v1/sync", new SyncRequest(0, []), Protocol.Json)).StatusCode == HttpStatusCode.Unauthorized, "and their devices are signed out");
        });

        await Check("web panel lists", async () =>
        {
            string users = await panel.GetStringAsync("/admin/api/users");
            string books = await panel.GetStringAsync("/admin/api/books");
            string activity = await panel.GetStringAsync("/admin/api/activity");
            var backup = await panel.GetAsync("/admin/api/backup");
            Expect(users.Contains("alice") && books.Contains("Family") && activity.Contains("Signed in") && backup.IsSuccessStatusCode && (await backup.Content.ReadAsByteArrayAsync()).Length > 4096, "users, books, activity and backup");
            Expect((await panel.SendAsync(Admin(HttpMethod.Delete, $"/admin/api/users/{bobId}"))).IsSuccessStatusCode, "delete an account");
        });

        Console.WriteLine(_failures == 0 ? "All server checks passed." : $"{_failures} server check(s) failed.");
        return _failures;
    }

    private sealed record JsonDoc(bool NeedsSetup, bool SignedIn, string? Username);
    private sealed record IdDoc(long Id);
    private sealed record IdDoc2(string Id);

    private static T Also<T>(this T x, Action<T> a) { a(x); return x; }
}
