using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Threading;
using ContactHawk.Models;
using ContactHawk.Sync;

namespace ContactHawk.Services;

/// <summary>
/// Sync with your own ContactHawk Server. Contacts with a server address book (<see cref="Contact.BookId"/>) sync;
/// contacts kept "on this PC only" never leave it. Groups sync with your own address book. Syncs after changes (a few
/// seconds later), every 5 minutes and at start; works offline and catches up. If two PCs change the same contact,
/// the newer edit wins. The device's sign-in token is kept encrypted for your Windows account (DPAPI).
/// </summary>
public static class SyncService
{
    private static AppSettings S => App.Settings;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private static DispatcherTimer? _timer, _debounce;
    private static bool _busy, _again;

    public static event EventHandler? StatusChanged;

    public static bool IsConnected => !string.IsNullOrEmpty(S.ServerUrl) && Token != null;
    public static bool Busy => _busy;
    public static string? LastError { get; private set; }
    public static IReadOnlyList<BookInfo> Books => S.ServerBooks;
    public static string? PersonalBook => S.ServerBooks.FirstOrDefault(b => b.Personal)?.Id;

    /// <summary>The book new contacts go in: your own server address book when connected, else this PC.</summary>
    public static string? DefaultBook => IsConnected ? PersonalBook : null;

    public static string BookName(string? bookId) =>
        bookId == null ? AddressBooks.ThisPc : S.ServerBooks.FirstOrDefault(b => b.Id == bookId)?.Name ?? AddressBooks.Server;

    public static string StatusText =>
        _busy ? "Syncing…" :
        LastError != null ? LastError :
        S.LastSync is DateTime t ? $"Synced {(t.Date == DateTime.Today ? t.ToString("h:mm tt") : t.ToString("MMM d, h:mm tt"))}" : "Not synced yet";

    /// <summary>Test hook: the token without DPAPI (the self-test signs in for real).</summary>
    private static string? _plainToken;

    private static string? Token
    {
        get
        {
            if (_plainToken != null) return _plainToken;
            if (string.IsNullOrEmpty(S.ServerToken)) return null;
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(S.ServerToken), null, DataProtectionScope.CurrentUser)); }
            catch { return null; }
        }
        set
        {
            if (SelfTest.IsRunning || Screenshots.IsRunning) { _plainToken = value; return; }
            S.ServerToken = value == null ? null : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
        }
    }

    private static void Changed() => StatusChanged?.Invoke(null, EventArgs.Empty);

    /// <summary>Starts syncing in the background (called once at startup).</summary>
    public static void Start()
    {
        if (SelfTest.IsRunning || Screenshots.IsRunning) return; // the self-test syncs when it chooses
        _timer = new DispatcherTimer(TimeSpan.FromMinutes(5), DispatcherPriority.Background, async (_, _) => await SyncNowAsync(), Dispatcher.CurrentDispatcher);
        _timer.Start();
        AddressBook.Saved += (_, _) =>
        {
            if (!IsConnected) return;
            _debounce ??= new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Background, async (_, _) => { _debounce!.Stop(); await SyncNowAsync(); }, Dispatcher.CurrentDispatcher);
            _debounce.Stop();
            _debounce.Start();
        };
        if (IsConnected && !AddressBook.InMemory) _ = SyncNowAsync();
    }

    private static string Url(string path) => S.ServerUrl!.TrimEnd('/') + path;

    /// <summary>"192.168.1.20" → "http://192.168.1.20:8592".</summary>
    public static string NormalizeUrl(string url)
    {
        url = url.Trim().TrimEnd('/');
        if (!url.Contains("://")) url = "http://" + url;
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.IsDefaultPort && u.Scheme == "http" && !url[(url.IndexOf("://") + 3)..].Contains(':'))
            url = $"{u.Scheme}://{u.Host}:{Protocol.DefaultPort}{u.AbsolutePath.TrimEnd('/')}";
        return url;
    }

    private static async Task<T> Send<T>(HttpMethod method, string path, object? body, bool auth = true)
    {
        using var req = new HttpRequestMessage(method, Url(path));
        if (auth && Token is string t) req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", t);
        if (body != null) req.Content = JsonContent.Create(body, body.GetType(), options: Protocol.Json);
        HttpResponseMessage res;
        try { res = await Http.SendAsync(req); }
        catch (TaskCanceledException) { throw new SyncProblem("The server didn't answer in time.", offline: true); }
        catch (HttpRequestException ex) { throw new SyncProblem($"Couldn't reach the server ({ex.Message}).", offline: true); }
        using (res)
        {
            if (!res.IsSuccessStatusCode)
            {
                ErrorResponse? err = null;
                try { err = await res.Content.ReadFromJsonAsync<ErrorResponse>(Protocol.Json); } catch { }
                throw new SyncProblem(err?.Message ?? $"The server said {(int)res.StatusCode} {res.ReasonPhrase}.", signedOut: (int)res.StatusCode == 401 && auth, status: (int)res.StatusCode);
            }
            if (typeof(T) == typeof(bool)) return (T)(object)true;
            return (await res.Content.ReadFromJsonAsync<T>(Protocol.Json))!;
        }
    }

    // ----- Connecting -----

    /// <summary>Signs this PC in. With <paramref name="upload"/>, the contacts already here go to your server address
    /// book too. Returns an error message, or null.</summary>
    public static async Task<string?> ConnectAsync(string url, string username, string password, bool upload)
    {
        string old = S.ServerUrl ?? "";
        S.ServerUrl = NormalizeUrl(url);
        try
        {
            var info = await Send<ServerInfo>(HttpMethod.Get, "/api/v1/info", null, auth: false);
            if (info.App != "ContactHawk Server") return "That address isn't a ContactHawk Server.";
            if (info.NeedsSetup) return "That server isn't set up yet. Open its web panel in a browser to create the first account.";
            var login = await Send<LoginResponse>(HttpMethod.Post, "/api/v1/login",
                new LoginRequest(username, password, Environment.MachineName, "Windows", App.VersionText), auth: false);
            Token = login.Token;
            S.ServerUser = login.Username;
            S.DeviceId = login.DeviceId;
            S.ServerCursor = 0;
            S.ServerBooks = [];
            S.LastSync = null;
            S.Save();
            AddressBook.Data.PendingDeletes.Clear();
            // Book ids from another server mean nothing here: everything starts on this PC only.
            foreach (var c in AddressBook.Data.Contacts) { c.ServerRev = 0; c.SyncedBook = null; c.BookId = null; c.AddressBook = AddressBooks.ThisPc; }
            foreach (var g in AddressBook.Data.Groups) { g.ServerRev = 0; g.Dirty = true; }
            AddressBook.Data.Groups.RemoveAll(g => g.Deleted);

            // First just look (so groups with the same name as the server's are merged), then upload.
            if (!await SyncNowAsync()) return LastError ?? "The first sync didn't work.";
            if (upload)
            {
                foreach (var c in AddressBook.Data.Contacts.Where(c => c.BookId == null)) { c.BookId = PersonalBook; c.Dirty = true; }
                AddressBook.SaveFromSync();
                if (!await SyncNowAsync()) return LastError;
            }
            Changed();
            return null;
        }
        catch (SyncProblem p)
        {
            if (Token == null) S.ServerUrl = old.Length > 0 ? old : null;
            S.Save();
            return p.Message;
        }
    }

    /// <summary>Signs this PC out. Every contact stays here, kept on this PC only.</summary>
    public static async Task DisconnectAsync()
    {
        try { if (IsConnected) await Send<bool>(HttpMethod.Post, "/api/v1/logout", null); } catch { /* signed out here anyway */ }
        Token = null;
        _plainToken = null;
        S.ServerUrl = null; S.ServerUser = null; S.DeviceId = null; S.ServerCursor = 0; S.LastSync = null; S.ServerBooks = [];
        S.Save();
        foreach (var c in AddressBook.Data.Contacts) { c.BookId = null; c.SyncedBook = null; c.ServerRev = 0; c.Dirty = true; c.AddressBook = AddressBooks.ThisPc; }
        foreach (var g in AddressBook.Data.Groups) { g.ServerRev = 0; g.Dirty = true; }
        AddressBook.Data.Groups.RemoveAll(g => g.Deleted);
        AddressBook.Data.PendingDeletes.Clear();
        LastError = null;
        AddressBook.SaveFromSync();
        Changed();
    }

    // ----- Syncing -----

    /// <summary>Sends what changed here and takes in what changed elsewhere. Returns false on failure (see LastError).</summary>
    public static async Task<bool> SyncNowAsync()
    {
        if (!IsConnected) return false;
        if (_busy)
        {
            // Already syncing: it goes round once more for anything new; wait for it to finish.
            _again = true;
            while (_busy) await Task.Delay(50);
            return LastError == null;
        }
        _busy = true;
        Changed();
        try
        {
            do
            {
                _again = false;
                var (request, sent, sentGroups, sentDeletes) = BuildRequest();
                var response = await Send<SyncResponse>(HttpMethod.Post, "/api/v1/sync", request);
                Apply(response, sent, sentGroups, sentDeletes);
            } while (_again);
            LastError = null;
            return true;
        }
        catch (SyncProblem p)
        {
            LastError = p.Offline ? "Offline: will sync when the server is back" : p.SignedOut ? "Signed out by the server. Sign in again in Devices & sync." : p.Message;
            if (p.SignedOut) { Token = null; S.Save(); }
            return false;
        }
        finally
        {
            _busy = false;
            Changed();
        }
    }

    public sealed record Sent(Contact Contact, DateTime Modified, string Book);

    /// <summary>Everything that changed here since the last sync.</summary>
    public static (SyncRequest Request, Dictionary<string, Sent> Contacts, Dictionary<string, DateTime> Groups, List<string> Deletes) BuildRequest()
    {
        var data = AddressBook.Data;
        var changes = new List<SyncRecord>();
        var sent = new Dictionary<string, Sent>();
        foreach (var c in data.Contacts)
        {
            if (c.SyncedBook != null && c.SyncedBook != c.BookId)
                changes.Add(new SyncRecord(c.SyncedBook, Protocol.KindContact, c.Id, 0, long.MaxValue, true, DateTime.Now, null));
            if (c.BookId != null && (c.Dirty || c.SyncedBook != c.BookId))
            {
                long baseRev = c.SyncedBook == c.BookId ? c.ServerRev : 0;
                changes.Add(new SyncRecord(c.BookId, Protocol.KindContact, c.Id, 0, baseRev, false, c.Modified, Protocol.ContactData(c)));
                sent[c.Id] = new Sent(c, c.Modified, c.BookId);
            }
        }
        var deletes = data.PendingDeletes.ToList();
        foreach (var d in deletes)
        {
            int slash = d.IndexOf('/');
            if (slash > 0) changes.Add(new SyncRecord(d[..slash], Protocol.KindContact, d[(slash + 1)..], 0, long.MaxValue, true, DateTime.Now, null));
        }
        var groups = new Dictionary<string, DateTime>();
        if (PersonalBook is string personal)
            foreach (var g in data.Groups.Where(g => g.Dirty))
            {
                changes.Add(new SyncRecord(personal, Protocol.KindGroup, g.Id, 0, g.ServerRev, g.Deleted, g.Modified, g.Deleted ? null : Protocol.GroupData(g)));
                groups[g.Id] = g.Modified;
            }
        return (new SyncRequest(S.ServerCursor, changes), sent, groups, deletes);
    }

    /// <summary>Takes in the server's answer: our accepted changes get their revisions, other changes are applied.</summary>
    public static void Apply(SyncResponse res, Dictionary<string, Sent> sent, Dictionary<string, DateTime> sentGroups, List<string> sentDeletes)
    {
        var data = AddressBook.Data;
        S.ServerBooks = res.Books;
        var conflicts = res.Conflicts.ToHashSet();
        foreach (var d in sentDeletes) data.PendingDeletes.Remove(d);

        foreach (var r in res.Records.OrderBy(r => r.Rev))
        {
            if (r.Kind == Protocol.KindGroup) ApplyGroup(r, sentGroups, conflicts);
            else if (r.Kind == Protocol.KindContact) ApplyContact(r, sent, conflicts);
        }

        // Contacts in a shared book you no longer have go (a copy you edited stays, on this PC only).
        var books = res.Books.Select(b => b.Id).ToHashSet();
        foreach (var c in data.Contacts.Where(c => c.BookId != null && !books.Contains(c.BookId)).ToList())
        {
            if (c.Dirty && c.SyncedBook != c.BookId) { c.BookId = null; c.SyncedBook = null; continue; }
            data.Contacts.Remove(c);
        }
        foreach (var c in data.Contacts) c.AddressBook = BookName(c.BookId);
        S.ServerCursor = res.Cursor;
        S.LastSync = DateTime.Now;
        S.Save();
        AddressBook.SaveFromSync();
    }

    private static void ApplyGroup(SyncRecord r, Dictionary<string, DateTime> sentGroups, HashSet<string> conflicts)
    {
        var data = AddressBook.Data;
        var g = data.Groups.FirstOrDefault(x => x.Id == r.Id);
        if (r.Deleted)
        {
            if (g == null) return;
            if (sentGroups.ContainsKey(r.Id) || !g.Dirty)
            {
                data.Groups.Remove(g);
                foreach (var c in data.Contacts) c.Groups.Remove(r.Id);
            }
            return;
        }
        if (g != null && sentGroups.TryGetValue(r.Id, out var mod) && g.Modified == mod && !conflicts.Contains(r.Id))
        {
            g.ServerRev = r.Rev;
            g.Dirty = false;
            return;
        }
        if (g != null && g.Dirty && g.Modified > r.Modified && !conflicts.Contains(r.Id)) { g.ServerRev = r.Rev; return; }
        if (Protocol.ReadGroup(r.Data) is not ContactGroup incoming) return;
        if (g == null)
        {
            // A group with the same name made here before syncing: use the server's and move people into it.
            var same = data.Groups.FirstOrDefault(x => x.ServerRev == 0 && !x.Deleted && x.Name.Equals(incoming.Name, StringComparison.CurrentCultureIgnoreCase) && !sentGroups.ContainsKey(x.Id));
            if (same != null)
            {
                foreach (var c in data.Contacts.Where(c => c.Groups.Contains(same.Id)))
                {
                    c.Groups.Remove(same.Id);
                    if (!c.Groups.Contains(r.Id)) c.Groups.Add(r.Id);
                    if (c.BookId != null) c.Dirty = true;
                }
                data.Groups.Remove(same);
            }
            g = new ContactGroup { Id = r.Id };
            data.Groups.Add(g);
        }
        g.Name = incoming.Name; g.Glyph = incoming.Glyph; g.Color = incoming.Color; g.RuleField = incoming.RuleField; g.RuleValue = incoming.RuleValue;
        g.Modified = r.Modified.ToLocalTime();
        g.ServerRev = r.Rev;
        g.Dirty = false;
        g.Deleted = false;
    }

    private static void ApplyContact(SyncRecord r, Dictionary<string, Sent> sent, HashSet<string> conflicts)
    {
        var data = AddressBook.Data;
        var c = data.Contacts.FirstOrDefault(x => x.Id == r.Id);
        if (r.Deleted)
        {
            if (c == null) return;
            if (c.BookId == r.Book && !(sent.TryGetValue(r.Id, out var s0) && s0.Book == r.Book)) data.Contacts.Remove(c); // deleted elsewhere
            else if (c.SyncedBook == r.Book && c.BookId != r.Book) c.SyncedBook = null; // our move out of that book went through
            return;
        }
        if (c != null && sent.TryGetValue(r.Id, out var s) && s.Book == r.Book && !conflicts.Contains(r.Id))
        {
            c.ServerRev = r.Rev;
            c.SyncedBook = r.Book;
            if (c.Modified == s.Modified) c.Dirty = false; // otherwise it changed again while syncing: send it next time
            return;
        }
        if (c != null && c.BookId != null && c.BookId != r.Book) return; // moved to another book here; that copy is old
        if (c != null && c.Dirty && c.BookId == r.Book && c.Modified > r.Modified.ToLocalTime() && !conflicts.Contains(r.Id))
        {
            c.ServerRev = r.Rev; // ours is newer: it wins on the next sync
            c.SyncedBook = r.Book;
            return;
        }
        if (Protocol.ReadContact(r.Data) is not Contact incoming) return;
        if (c == null)
        {
            c = incoming;
            c.Id = r.Id;
            data.Contacts.Add(c);
        }
        else
        {
            c.CopyFrom(incoming);
            c.Created = incoming.Created;
        }
        c.Deleted = incoming.Deleted;
        c.Modified = incoming.Modified;
        c.BookId = c.SyncedBook = r.Book;
        c.ServerRev = r.Rev;
        c.Dirty = false;
        c.AddressBook = BookName(r.Book);
    }

    // ----- Devices and password -----

    public static Task<List<DeviceInfo>> DevicesAsync() => Send<List<DeviceInfo>>(HttpMethod.Get, "/api/v1/devices", null);

    public static Task SignOutDeviceAsync(string id) => Send<bool>(HttpMethod.Delete, $"/api/v1/devices/{Uri.EscapeDataString(id)}", null);

    public static Task ChangePasswordAsync(string oldPassword, string newPassword) =>
        Send<bool>(HttpMethod.Post, "/api/v1/password", new PasswordChange(oldPassword, newPassword));

    /// <summary>The CardDAV address for phones and other apps.</summary>
    public static string? CardDavUrl => S.ServerUrl == null ? null : S.ServerUrl.TrimEnd('/') + "/dav/";
}

public sealed class SyncProblem(string message, bool offline = false, bool signedOut = false, int status = 0) : Exception(message)
{
    public bool Offline { get; } = offline;
    public bool SignedOut { get; } = signedOut;
    public int Status { get; } = status;
}
