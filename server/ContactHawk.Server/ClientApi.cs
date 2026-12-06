using ContactHawk.Sync;

namespace ContactHawk.Server;

/// <summary>The API the ContactHawk app syncs with (/api/v1). See ContactHawk.Sync.Protocol.</summary>
public static class ClientApi
{
    public static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();

    public static Session Me(HttpContext http) =>
        http.Items["session"] as Session ?? throw new ApiProblem(401, "signed_out", "This device was signed out. Sign in again in Devices & sync.");

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/v1/info", (Store store) =>
            new ServerInfo("ContactHawk Server", ServerState.Version, Protocol.Version, store.NeedsSetup, store.Running));

        app.MapPost("/api/v1/login", (LoginRequest req, Store store, HttpContext http) =>
        {
            if (store.NeedsSetup) throw new ApiProblem(409, "needs_setup", "This server isn't set up yet. Open its web panel to create the first account.");
            var user = store.CheckLogin(req.Username ?? "", req.Password ?? "")
                ?? throw new ApiProblem(401, "wrong_password", "That username and password don't match an account on this server.");
            var (token, id) = store.CreateSession(user, req.DeviceName ?? "Device", req.Platform ?? "", req.AppVersion ?? "", Ip(http));
            return new LoginResponse(token, id, user.Username, user.IsAdmin);
        });

        app.MapPost("/api/v1/logout", (Store store, HttpContext http) =>
        {
            var me = Me(http);
            store.DeleteSession(me.Id);
            store.Log("sign-in", me.User.Username, $"Signed out on {me.DeviceName}");
            return Results.NoContent();
        });

        app.MapPost("/api/v1/sync", (SyncRequest req, Store store, HttpContext http) => Sync(req, store, Me(http).User));

        app.MapGet("/api/v1/devices", (Store store, HttpContext http) =>
        {
            var me = Me(http);
            return store.Sessions(me.User.Id).Select(s => new DeviceInfo(s.Id, s.Name, s.Platform, s.Version, s.LastSeen, s.Id == me.Id)).ToList();
        });

        app.MapDelete("/api/v1/devices/{id}", (string id, Store store, HttpContext http) =>
        {
            var me = Me(http);
            if (!store.DeleteSession(id, me.User.Id)) throw new ApiProblem(404, "not_found", "No such device.");
            store.Log("sign-in", me.User.Username, "Signed out another device");
            return Results.NoContent();
        });

        app.MapPost("/api/v1/password", (PasswordChange req, Store store, HttpContext http) =>
        {
            var me = Me(http);
            if (store.CheckLogin(me.User.Username, req.OldPassword ?? "") == null) throw new ApiProblem(400, "wrong_password", "Your current password isn't right.");
            store.SetPassword(me.User.Id, req.NewPassword ?? "");
            store.Log("account", me.User.Username, "Password changed");
            return Results.NoContent();
        });
    }

    /// <summary>Saves the sender's changes (unless someone saved a newer edit first), then returns everything that
    /// changed in the person's books since their cursor.</summary>
    public static SyncResponse Sync(SyncRequest req, Store store, User user)
    {
        var books = store.BooksFor(user.Id);
        string personal = books.First(b => b.OwnerId == user.Id).Id;
        var conflicts = new List<string>();
        foreach (var ch in req.Changes ?? [])
        {
            var book = books.FirstOrDefault(b => b.Id == ch.Book);
            if (book == null) continue; // a book they've lost access to: the response's book list tells the app
            if (!book.CanEdit) { conflicts.Add(ch.Id); continue; }
            if (ch.Kind == Protocol.KindGroup && ch.Book != personal) continue;
            if (ch.Kind is not (Protocol.KindContact or Protocol.KindGroup)) continue;
            if (!ch.Deleted && ch.Data == null) throw new ApiProblem(400, "bad_request", "A change without data.");
            if (store.Put(ch.Book, ch.Kind, ch.Id, ch.BaseRev, ch.Modified, ch.Deleted, ch.Data) == null) conflicts.Add(ch.Id);
        }
        long cursor = store.Seq();
        var records = new List<SyncRecord>();
        foreach (var b in books)
        {
            // A book they joined after their last sync comes whole; the rest, just what changed.
            long since = b.JoinedSeq > req.Cursor ? 0 : req.Cursor;
            records.AddRange(store.Records(b.Id, since).Where(r => r.Seq <= cursor)
                .Select(r => new SyncRecord(r.Book, r.Kind, r.Id, r.Seq, 0, r.Deleted, r.Modified, r.Data)));
        }
        if (req.Changes?.Count > 0) store.Log("sync", user.Username, $"Synced {req.Changes.Count} change{(req.Changes.Count == 1 ? "" : "s")}");
        var bookInfos = books.Select(b => new BookInfo(b.Id, b.OwnerId == user.Id ? "My contacts" : b.Name, b.OwnerId == user.Id, b.CanEdit, b.Members)).ToList();
        return new SyncResponse(cursor, records, bookInfos, conflicts);
    }
}

/// <summary>Version and request counts for the web panel.</summary>
public sealed class ServerState
{
    public static string Version { get; } = typeof(ServerState).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
    public DateTime Started { get; } = DateTime.UtcNow;
    private long _requests, _errors;
    public long Requests => Interlocked.Read(ref _requests);
    public long Errors => Interlocked.Read(ref _errors);
    public void Count(bool error) { Interlocked.Increment(ref _requests); if (error) Interlocked.Increment(ref _errors); }
}

/// <summary>Keeps the last few hundred log lines for the web panel's Logs page.</summary>
public sealed class LogBuffer : ILoggerProvider
{
    private readonly Queue<object> _lines = new();
    public ILogger CreateLogger(string category) => new L(this, category);
    public void Dispose() { }

    public List<object> Lines() { lock (_lines) return [.. _lines.Reverse()]; }

    private void Add(LogLevel level, string category, string text)
    {
        lock (_lines)
        {
            _lines.Enqueue(new { at = DateTime.UtcNow, level = level.ToString(), category = category.Split('.').Last(), text });
            while (_lines.Count > 500) _lines.Dequeue();
        }
    }

    private sealed class L(LogBuffer owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level >= LogLevel.Information;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format)
        {
            if (!IsEnabled(level)) return;
            owner.Add(level, category, format(state, ex) + (ex != null ? " — " + ex.Message : ""));
        }
    }
}
