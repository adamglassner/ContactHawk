using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using ContactHawk.Sync;
using Microsoft.Data.Sqlite;

namespace ContactHawk.Server;

/// <summary>An error the API returns as { error, message } with an HTTP status.</summary>
public sealed class ApiProblem(int status, string error, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Error { get; } = error;
}

public sealed record User(long Id, string Username, bool IsAdmin, bool Disabled, DateTime Created, DateTime? LastSeen);

public sealed record Session(string Id, User User, string DeviceName, string Platform, string AppVersion, DateTime LastSeen);

/// <summary>
/// Everything the server keeps, in one SQLite file (contacthawk.db in the data folder): accounts, signed-in devices,
/// address books and their members, contacts and groups (as the app's JSON, with a revision number from one counter
/// that only goes up), settings and the activity log. Writes are serialized.
/// </summary>
public sealed class Store
{
    public string DbPath { get; }
    private readonly string _cs;
    private readonly object _write = new();
    private const int Iterations = 210_000;

    public Store(ServerConfig config)
    {
        Directory.CreateDirectory(config.DataFolder);
        DbPath = Path.Combine(config.DataFolder, "contacthawk.db");
        _cs = new SqliteConnectionStringBuilder { DataSource = DbPath, Cache = SqliteCacheMode.Shared, DefaultTimeout = 30 }.ToString();
        Migrate();
    }

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(_cs);
        c.Open();
        Exec(c, "PRAGMA foreign_keys = ON;");
        return c;
    }

    private static int Exec(SqliteConnection c, string sql, params (string, object?)[] args)
    {
        using var cmd = Cmd(c, sql, args);
        return cmd.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection c, string sql, params (string, object?)[] args)
    {
        using var cmd = Cmd(c, sql, args);
        return cmd.ExecuteScalar();
    }

    private static SqliteCommand Cmd(SqliteConnection c, string sql, params (string, object?)[] args)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (k, v) in args) cmd.Parameters.AddWithValue(k, v ?? DBNull.Value);
        return cmd;
    }

    private static string Now => DateTime.UtcNow.ToString("O");
    private static DateTime Parse(string s) => DateTime.Parse(s, null, System.Globalization.DateTimeStyles.RoundtripKind);

    private void Migrate()
    {
        using var c = Open();
        Exec(c, "PRAGMA journal_mode = WAL;");
        Exec(c, """
            CREATE TABLE IF NOT EXISTS users (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                username TEXT NOT NULL UNIQUE COLLATE NOCASE,
                hash BLOB NOT NULL, salt BLOB NOT NULL, iterations INTEGER NOT NULL,
                is_admin INTEGER NOT NULL DEFAULT 0, disabled INTEGER NOT NULL DEFAULT 0,
                created TEXT NOT NULL, last_seen TEXT
            );
            CREATE TABLE IF NOT EXISTS sessions (
                id TEXT PRIMARY KEY, token_hash BLOB NOT NULL UNIQUE,
                user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                device_name TEXT NOT NULL, platform TEXT NOT NULL, app_version TEXT NOT NULL,
                ip TEXT, created TEXT NOT NULL, last_seen TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS admin_sessions (
                token_hash BLOB PRIMARY KEY, user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE, expires TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS books (
                id TEXT PRIMARY KEY, name TEXT NOT NULL,
                owner_id INTEGER REFERENCES users(id) ON DELETE CASCADE,
                created TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS book_members (
                book_id TEXT NOT NULL REFERENCES books(id) ON DELETE CASCADE,
                user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                can_edit INTEGER NOT NULL DEFAULT 1, joined_seq INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (book_id, user_id)
            );
            CREATE TABLE IF NOT EXISTS records (
                book_id TEXT NOT NULL REFERENCES books(id) ON DELETE CASCADE,
                kind TEXT NOT NULL, id TEXT NOT NULL,
                seq INTEGER NOT NULL, modified TEXT NOT NULL, deleted INTEGER NOT NULL, data TEXT,
                PRIMARY KEY (book_id, kind, id)
            );
            CREATE INDEX IF NOT EXISTS records_by_seq ON records(book_id, seq);
            CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS activity (
                id INTEGER PRIMARY KEY AUTOINCREMENT, at TEXT NOT NULL, kind TEXT NOT NULL, username TEXT, detail TEXT NOT NULL
            );
            """);
    }

    // ----- Settings -----

    public string? Setting(string key)
    {
        using var c = Open();
        return Scalar(c, "SELECT value FROM meta WHERE key = $k", ("$k", key)) as string;
    }

    public void SetSetting(string key, string value)
    {
        lock (_write)
        {
            using var c = Open();
            Exec(c, "INSERT INTO meta(key, value) VALUES($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value", ("$k", key), ("$v", value));
        }
    }

    /// <summary>Syncing can be paused from the web panel (the panel and CardDAV sign-in still work).</summary>
    public bool Running
    {
        get => Setting("running") != "false";
        set => SetSetting("running", value ? "true" : "false");
    }

    // ----- Activity -----

    public void Log(string kind, string? username, string detail)
    {
        lock (_write)
        {
            using var c = Open();
            Exec(c, "INSERT INTO activity(at, kind, username, detail) VALUES($a, $k, $u, $d)", ("$a", Now), ("$k", kind), ("$u", username), ("$d", detail));
            Exec(c, "DELETE FROM activity WHERE id <= (SELECT MAX(id) - 2000 FROM activity)");
        }
    }

    public List<object> Activity(int count = 200)
    {
        using var c = Open();
        using var cmd = Cmd(c, "SELECT at, kind, username, detail FROM activity ORDER BY id DESC LIMIT $n", ("$n", count));
        using var r = cmd.ExecuteReader();
        var list = new List<object>();
        while (r.Read()) list.Add(new { at = Parse(r.GetString(0)), kind = r.GetString(1), username = r.IsDBNull(2) ? null : r.GetString(2), detail = r.GetString(3) });
        return list;
    }

    // ----- Accounts -----

    public static byte[] Hash(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, 32);

    public static string CheckUsername(string username)
    {
        username = username.Trim();
        if (username.Length is < 2 or > 64 || !username.All(ch => char.IsLetterOrDigit(ch) || ch is '.' or '-' or '_' or '@'))
            throw new ApiProblem(400, "bad_username", "Usernames are 2 to 64 letters, numbers, dots, dashes, underscores or @.");
        return username;
    }

    public static void CheckPassword(string password)
    {
        if (password.Length < 8) throw new ApiProblem(400, "weak_password", "Passwords need at least 8 characters.");
    }

    public int UserCount()
    {
        using var c = Open();
        return Convert.ToInt32(Scalar(c, "SELECT COUNT(*) FROM users"));
    }

    public bool NeedsSetup => UserCount() == 0;

    public User CreateUser(string username, string password, bool admin)
    {
        username = CheckUsername(username);
        CheckPassword(password);
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Hash(password, salt, Iterations);
        lock (_write)
        {
            using var c = Open();
            using var tx = c.BeginTransaction();
            if (Scalar(c, "SELECT id FROM users WHERE username = $u", ("$u", username)) != null)
                throw new ApiProblem(409, "username_taken", $"There's already an account called {username}.");
            Exec(c, "INSERT INTO users(username, hash, salt, iterations, is_admin, created) VALUES($u, $h, $s, $i, $a, $c)",
                ("$u", username), ("$h", hash), ("$s", salt), ("$i", Iterations), ("$a", admin ? 1 : 0), ("$c", Now));
            long id = Convert.ToInt64(Scalar(c, "SELECT last_insert_rowid()"));
            string book = NewId();
            Exec(c, "INSERT INTO books(id, name, owner_id, created) VALUES($b, 'My contacts', $o, $c)", ("$b", book), ("$o", id), ("$c", Now));
            Exec(c, "INSERT INTO book_members(book_id, user_id, can_edit, joined_seq) VALUES($b, $u, 1, $s)", ("$b", book), ("$u", id), ("$s", CurrentSeq(c)));
            tx.Commit();
        }
        Log("account", username, admin ? "Admin account created" : "Account created");
        return FindUser(username)!;
    }

    private static User ReadUser(SqliteDataReader r) =>
        new(r.GetInt64(0), r.GetString(1), r.GetInt64(2) == 1, r.GetInt64(3) == 1, Parse(r.GetString(4)), r.IsDBNull(5) ? null : Parse(r.GetString(5)));

    private const string UserCols = "id, username, is_admin, disabled, created, last_seen";

    public User? FindUser(string username)
    {
        using var c = Open();
        using var cmd = Cmd(c, $"SELECT {UserCols} FROM users WHERE username = $u", ("$u", username.Trim()));
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadUser(r) : null;
    }

    public User? FindUser(long id)
    {
        using var c = Open();
        using var cmd = Cmd(c, $"SELECT {UserCols} FROM users WHERE id = $i", ("$i", id));
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadUser(r) : null;
    }

    public List<User> Users()
    {
        using var c = Open();
        using var cmd = Cmd(c, $"SELECT {UserCols} FROM users ORDER BY username");
        using var r = cmd.ExecuteReader();
        var list = new List<User>();
        while (r.Read()) list.Add(ReadUser(r));
        return list;
    }

    // Failed sign-ins: 10 per username per 15 minutes, then wait.
    private readonly ConcurrentDictionary<string, (int Count, DateTime Since)> _failures = new(StringComparer.OrdinalIgnoreCase);
    // CardDAV signs in on every request: remember good passwords for a few minutes (by a hash, never the password).
    private readonly ConcurrentDictionary<string, (long UserId, DateTime Until)> _recent = new();

    /// <summary>The account if the password is right (and it isn't disabled); null otherwise.</summary>
    public User? CheckLogin(string username, string password)
    {
        username = username.Trim();
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(username.ToLowerInvariant() + "\n" + password)));
        if (_recent.TryGetValue(key, out var hit) && hit.Until > DateTime.UtcNow && FindUser(hit.UserId) is { Disabled: false } cached) return cached;

        if (_failures.TryGetValue(username, out var f) && f.Count >= 10 && DateTime.UtcNow - f.Since < TimeSpan.FromMinutes(15))
            throw new ApiProblem(429, "too_many_attempts", "Too many wrong passwords. Wait 15 minutes and try again.");
        byte[]? hash = null, salt = null;
        int iterations = 0;
        long id = 0;
        using (var c = Open())
        using (var cmd = Cmd(c, "SELECT id, hash, salt, iterations FROM users WHERE username = $u", ("$u", username)))
        using (var r = cmd.ExecuteReader())
        {
            if (r.Read()) { id = r.GetInt64(0); hash = (byte[])r[1]; salt = (byte[])r[2]; iterations = r.GetInt32(3); }
        }
        bool ok = hash != null && CryptographicOperations.FixedTimeEquals(hash, Hash(password, salt!, iterations));
        if (!ok)
        {
            _failures.AddOrUpdate(username, (1, DateTime.UtcNow), (_, old) => DateTime.UtcNow - old.Since > TimeSpan.FromMinutes(15) ? (1, DateTime.UtcNow) : (old.Count + 1, old.Since));
            return null;
        }
        _failures.TryRemove(username, out _);
        var user = FindUser(id);
        if (user == null || user.Disabled) return null;
        _recent[key] = (id, DateTime.UtcNow.AddMinutes(5));
        return user;
    }

    public void SetPassword(long userId, string password)
    {
        CheckPassword(password);
        var salt = RandomNumberGenerator.GetBytes(16);
        lock (_write)
        {
            using var c = Open();
            Exec(c, "UPDATE users SET hash = $h, salt = $s, iterations = $i WHERE id = $id", ("$h", Hash(password, salt, Iterations)), ("$s", salt), ("$i", Iterations), ("$id", userId));
        }
        _recent.Clear();
    }

    public void SetAdmin(long userId, bool admin)
    {
        if (!admin && Users().Count(u => u.IsAdmin && u.Id != userId) == 0) throw new ApiProblem(400, "last_admin", "There has to be at least one admin.");
        lock (_write) { using var c = Open(); Exec(c, "UPDATE users SET is_admin = $a WHERE id = $id", ("$a", admin ? 1 : 0), ("$id", userId)); }
    }

    public void SetDisabled(long userId, bool disabled)
    {
        lock (_write)
        {
            using var c = Open();
            Exec(c, "UPDATE users SET disabled = $d WHERE id = $id", ("$d", disabled ? 1 : 0), ("$id", userId));
            if (disabled)
            {
                Exec(c, "DELETE FROM sessions WHERE user_id = $id", ("$id", userId));
                Exec(c, "DELETE FROM admin_sessions WHERE user_id = $id", ("$id", userId));
            }
        }
        _recent.Clear();
    }

    public void DeleteUser(long userId)
    {
        var u = FindUser(userId) ?? throw new ApiProblem(404, "not_found", "No such account.");
        if (u.IsAdmin && Users().Count(x => x.IsAdmin) == 1) throw new ApiProblem(400, "last_admin", "You can't delete the only admin.");
        lock (_write) { using var c = Open(); Exec(c, "DELETE FROM users WHERE id = $id", ("$id", userId)); }
        _recent.Clear();
        Log("account", u.Username, "Account deleted with its contacts");
    }

    // ----- Device sessions (the apps) -----

    private static byte[] TokenHash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    public (string Token, string DeviceId) CreateSession(User user, string device, string platform, string appVersion, string? ip)
    {
        string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        string id = NewId();
        lock (_write)
        {
            using var c = Open();
            Exec(c, "INSERT INTO sessions(id, token_hash, user_id, device_name, platform, app_version, ip, created, last_seen) VALUES($i, $t, $u, $d, $p, $v, $ip, $c, $c)",
                ("$i", id), ("$t", TokenHash(token)), ("$u", user.Id), ("$d", Trim(device, 80)), ("$p", Trim(platform, 40)), ("$v", Trim(appVersion, 20)), ("$ip", ip), ("$c", Now));
            Exec(c, "UPDATE users SET last_seen = $n WHERE id = $u", ("$n", Now), ("$u", user.Id));
        }
        Log("sign-in", user.Username, $"Signed in on {device}");
        return (token, id);
    }

    private static string Trim(string s, int max) => s.Length > max ? s[..max] : s;

    public Session? FindSession(string token)
    {
        using var c = Open();
        using var cmd = Cmd(c, $"SELECT s.id, s.device_name, s.platform, s.app_version, s.last_seen, u.{UserCols.Replace(", ", ", u.")} FROM sessions s JOIN users u ON u.id = s.user_id WHERE s.token_hash = $t", ("$t", TokenHash(token)));
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        var user = new User(r.GetInt64(5), r.GetString(6), r.GetInt64(7) == 1, r.GetInt64(8) == 1, Parse(r.GetString(9)), r.IsDBNull(10) ? null : Parse(r.GetString(10)));
        if (user.Disabled) return null;
        var lastSeen = Parse(r.GetString(4));
        string id = r.GetString(0);
        if (DateTime.UtcNow - lastSeen > TimeSpan.FromMinutes(1))
            lock (_write)
            {
                using var w = Open();
                Exec(w, "UPDATE sessions SET last_seen = $n WHERE id = $i", ("$n", Now), ("$i", id));
                Exec(w, "UPDATE users SET last_seen = $n WHERE id = $u", ("$n", Now), ("$u", user.Id));
            }
        return new Session(id, user, r.GetString(1), r.GetString(2), r.GetString(3), lastSeen);
    }

    public List<(string Id, string Name, string Platform, string Version, DateTime LastSeen, string Username)> Sessions(long? userId = null)
    {
        using var c = Open();
        const string sql = "SELECT s.id, s.device_name, s.platform, s.app_version, s.last_seen, u.username FROM sessions s JOIN users u ON u.id = s.user_id";
        using var cmd = userId != null
            ? Cmd(c, sql + " WHERE s.user_id = $u ORDER BY s.last_seen DESC", ("$u", userId))
            : Cmd(c, sql + " ORDER BY s.last_seen DESC");
        using var r = cmd.ExecuteReader();
        var list = new List<(string, string, string, string, DateTime, string)>();
        while (r.Read()) list.Add((r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), Parse(r.GetString(4)), r.GetString(5)));
        return list;
    }

    public bool DeleteSession(string id, long? userId = null)
    {
        lock (_write)
        {
            using var c = Open();
            return userId != null
                ? Exec(c, "DELETE FROM sessions WHERE id = $i AND user_id = $u", ("$i", id), ("$u", userId)) > 0
                : Exec(c, "DELETE FROM sessions WHERE id = $i", ("$i", id)) > 0;
        }
    }

    // ----- Web panel sessions -----

    public string CreateAdminSession(User user)
    {
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        lock (_write)
        {
            using var c = Open();
            Exec(c, "DELETE FROM admin_sessions WHERE expires < $n", ("$n", Now));
            Exec(c, "INSERT INTO admin_sessions(token_hash, user_id, expires) VALUES($t, $u, $e)", ("$t", TokenHash(token)), ("$u", user.Id), ("$e", DateTime.UtcNow.AddHours(12).ToString("O")));
        }
        return token;
    }

    public User? AdminSession(string? token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        using var c = Open();
        var id = Scalar(c, "SELECT user_id FROM admin_sessions WHERE token_hash = $t AND expires > $n", ("$t", TokenHash(token)), ("$n", Now));
        return id is long uid && FindUser(uid) is { IsAdmin: true, Disabled: false } u ? u : null;
    }

    public void EndAdminSession(string? token)
    {
        if (string.IsNullOrEmpty(token)) return;
        lock (_write) { using var c = Open(); Exec(c, "DELETE FROM admin_sessions WHERE token_hash = $t", ("$t", TokenHash(token))); }
    }

    // ----- Address books -----

    public static string NewId() => Guid.NewGuid().ToString("N")[..12];

    private static long CurrentSeq(SqliteConnection c) => long.TryParse(Scalar(c, "SELECT value FROM meta WHERE key = 'seq'") as string, out long s) ? s : 0;

    private static long NextSeq(SqliteConnection c)
    {
        long next = CurrentSeq(c) + 1;
        Exec(c, "INSERT INTO meta(key, value) VALUES('seq', $s) ON CONFLICT(key) DO UPDATE SET value = excluded.value", ("$s", next.ToString()));
        return next;
    }

    public sealed record BookRow(string Id, string Name, long? OwnerId, bool CanEdit, long JoinedSeq, int Members, int Contacts);

    /// <summary>The books a person can use: their own, then shared ones.</summary>
    public List<BookRow> BooksFor(long userId)
    {
        using var c = Open();
        using var cmd = Cmd(c, """
            SELECT b.id, b.name, b.owner_id, m.can_edit, m.joined_seq,
                   (SELECT COUNT(*) FROM book_members x WHERE x.book_id = b.id),
                   (SELECT COUNT(*) FROM records r WHERE r.book_id = b.id AND r.kind = 'contact' AND r.deleted = 0)
            FROM books b JOIN book_members m ON m.book_id = b.id WHERE m.user_id = $u ORDER BY b.owner_id IS NULL, b.name
            """, ("$u", userId));
        using var r = cmd.ExecuteReader();
        var list = new List<BookRow>();
        while (r.Read()) list.Add(new(r.GetString(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetInt64(2), r.GetInt64(3) == 1, r.GetInt64(4), r.GetInt32(5), r.GetInt32(6)));
        return list;
    }

    public BookRow? Book(long userId, string bookId) => BooksFor(userId).FirstOrDefault(b => b.Id == bookId);

    public string PersonalBook(long userId) => BooksFor(userId).First(b => b.OwnerId == userId).Id;

    /// <summary>Every shared (family) address book with its members, for the web panel.</summary>
    public List<object> SharedBooks()
    {
        using var c = Open();
        var books = new List<(string Id, string Name, string Created)>();
        using (var cmd = Cmd(c, "SELECT id, name, created FROM books WHERE owner_id IS NULL ORDER BY name"))
        using (var r = cmd.ExecuteReader())
            while (r.Read()) books.Add((r.GetString(0), r.GetString(1), r.GetString(2)));
        var result = new List<object>();
        foreach (var b in books)
        {
            var members = new List<object>();
            using (var cmd = Cmd(c, "SELECT u.id, u.username, m.can_edit FROM book_members m JOIN users u ON u.id = m.user_id WHERE m.book_id = $b ORDER BY u.username", ("$b", b.Id)))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) members.Add(new { userId = r.GetInt64(0), username = r.GetString(1), canEdit = r.GetInt64(2) == 1 });
            long count = Convert.ToInt64(Scalar(c, "SELECT COUNT(*) FROM records WHERE book_id = $b AND kind = 'contact' AND deleted = 0", ("$b", b.Id)));
            result.Add(new { id = b.Id, name = b.Name, created = Parse(b.Created), contacts = count, members });
        }
        return result;
    }

    public string CreateSharedBook(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > 80) throw new ApiProblem(400, "bad_name", "Give the address book a name (up to 80 characters).");
        string id = NewId();
        lock (_write) { using var c = Open(); Exec(c, "INSERT INTO books(id, name, owner_id, created) VALUES($i, $n, NULL, $c)", ("$i", id), ("$n", name), ("$c", Now)); }
        Log("book", null, $"Shared address book {name} created");
        return id;
    }

    public void RenameBook(string id, string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > 80) throw new ApiProblem(400, "bad_name", "Give the address book a name (up to 80 characters).");
        lock (_write)
        {
            using var c = Open();
            if (Exec(c, "UPDATE books SET name = $n WHERE id = $i AND owner_id IS NULL", ("$n", name), ("$i", id)) == 0) throw new ApiProblem(404, "not_found", "No such shared address book.");
            NextSeq(c); // apps pick up the new name on their next sync
        }
    }

    public void DeleteSharedBook(string id)
    {
        lock (_write)
        {
            using var c = Open();
            if (Exec(c, "DELETE FROM books WHERE id = $i AND owner_id IS NULL", ("$i", id)) == 0) throw new ApiProblem(404, "not_found", "No such shared address book.");
            NextSeq(c);
        }
        Log("book", null, "Shared address book deleted");
    }

    public void SetMember(string bookId, long userId, bool member, bool canEdit = true)
    {
        lock (_write)
        {
            using var c = Open();
            if (Scalar(c, "SELECT owner_id FROM books WHERE id = $b", ("$b", bookId)) is not DBNull) throw new ApiProblem(400, "not_shared", "Only shared address books have members.");
            if (member)
                Exec(c, "INSERT INTO book_members(book_id, user_id, can_edit, joined_seq) VALUES($b, $u, $e, $s) ON CONFLICT(book_id, user_id) DO UPDATE SET can_edit = excluded.can_edit",
                    ("$b", bookId), ("$u", userId), ("$e", canEdit ? 1 : 0), ("$s", NextSeq(c)));
            else
            {
                Exec(c, "DELETE FROM book_members WHERE book_id = $b AND user_id = $u", ("$b", bookId), ("$u", userId));
                NextSeq(c);
            }
        }
    }

    // ----- Records -----

    public sealed record Rec(string Book, string Kind, string Id, long Seq, DateTime Modified, bool Deleted, string? Data);

    private static Rec ReadRec(SqliteDataReader r) =>
        new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt64(3), Parse(r.GetString(4)), r.GetInt64(5) == 1, r.IsDBNull(6) ? null : r.GetString(6));

    public Rec? Record(string book, string kind, string id)
    {
        using var c = Open();
        using var cmd = Cmd(c, "SELECT book_id, kind, id, seq, modified, deleted, data FROM records WHERE book_id = $b AND kind = $k AND id = $i", ("$b", book), ("$k", kind), ("$i", id));
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadRec(r) : null;
    }

    /// <summary>Records in a book (all, or changed after <paramref name="sinceSeq"/>), oldest change first.</summary>
    public List<Rec> Records(string book, long sinceSeq = 0, string? kind = null, bool includeDeleted = true)
    {
        using var c = Open();
        string sql = "SELECT book_id, kind, id, seq, modified, deleted, data FROM records WHERE book_id = $b AND seq > $s" +
            (kind != null ? " AND kind = $k" : "") + (includeDeleted ? "" : " AND deleted = 0") + " ORDER BY seq";
        using var cmd = kind != null ? Cmd(c, sql, ("$b", book), ("$s", sinceSeq), ("$k", kind)) : Cmd(c, sql, ("$b", book), ("$s", sinceSeq));
        using var r = cmd.ExecuteReader();
        var list = new List<Rec>();
        while (r.Read()) list.Add(ReadRec(r));
        return list;
    }

    public long Seq()
    {
        using var c = Open();
        return CurrentSeq(c);
    }

    /// <summary>Highest revision in one book (CardDAV's collection tag).</summary>
    public long BookSeq(string book)
    {
        using var c = Open();
        return Scalar(c, "SELECT MAX(seq) FROM records WHERE book_id = $b", ("$b", book)) is long s ? s : 0;
    }

    /// <summary>Saves one record unless the server already has a newer edit the sender hadn't seen. Returns the new
    /// revision, or null for a conflict.</summary>
    public long? Put(string book, string kind, string id, long baseRev, DateTime modified, bool deleted, string? data)
    {
        if (id.Length is 0 or > 200) throw new ApiProblem(400, "bad_id", "Bad record id.");
        if (data != null && data.Length > 8 * 1024 * 1024) throw new ApiProblem(413, "too_big", "That contact is too big (photos are limited to a few MB).");
        lock (_write)
        {
            using var c = Open();
            using var tx = c.BeginTransaction();
            using (var cmd = Cmd(c, "SELECT seq, modified FROM records WHERE book_id = $b AND kind = $k AND id = $i", ("$b", book), ("$k", kind), ("$i", id)))
            using (var r = cmd.ExecuteReader())
            {
                if (r.Read() && r.GetInt64(0) > baseRev && Parse(r.GetString(1)) > modified.ToUniversalTime()) return null;
            }
            long seq = NextSeq(c);
            Exec(c, """
                INSERT INTO records(book_id, kind, id, seq, modified, deleted, data) VALUES($b, $k, $i, $s, $m, $d, $data)
                ON CONFLICT(book_id, kind, id) DO UPDATE SET seq = excluded.seq, modified = excluded.modified, deleted = excluded.deleted, data = excluded.data
                """, ("$b", book), ("$k", kind), ("$i", id), ("$s", seq), ("$m", modified.ToUniversalTime().ToString("O")), ("$d", deleted ? 1 : 0), ("$data", deleted ? null : data));
            tx.Commit();
            return seq;
        }
    }

    public (int Users, int Devices, int Contacts, int Books, long Size) Totals()
    {
        using var c = Open();
        int Count(string sql) => Convert.ToInt32(Scalar(c, sql));
        long size = new FileInfo(DbPath).Length + (File.Exists(DbPath + "-wal") ? new FileInfo(DbPath + "-wal").Length : 0);
        return (Count("SELECT COUNT(*) FROM users"), Count("SELECT COUNT(*) FROM sessions"),
            Count("SELECT COUNT(*) FROM records WHERE kind = 'contact' AND deleted = 0"), Count("SELECT COUNT(*) FROM books WHERE owner_id IS NULL"), size);
    }

    /// <summary>A consistent copy of the database (for the panel's Back up button).</summary>
    public void Backup(string path)
    {
        using var c = Open();
        using var dest = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
        dest.Open();
        c.BackupDatabase(dest);
    }
}
