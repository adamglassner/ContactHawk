namespace ContactHawk.Server;

public sealed record Credentials(string? Username, string? Password);
public sealed record NewUser(string? Username, string? Password, bool Admin);
public sealed record UserChange(bool? Admin, bool? Disabled);
public sealed record NewPassword(string? Password);
public sealed record BookName(string? Name);
public sealed record Membership(long UserId, bool Member, bool CanEdit = true);
public sealed record RunningChange(bool Running);

/// <summary>The web panel's API (/admin/api): set up, sign in, accounts, devices, shared address books, activity,
/// logs, pausing sync and backups. Admin accounts sign in to the panel with their normal username and password.</summary>
public static class AdminApi
{
    public const string Cookie = "ch_admin";

    private static User Admin(HttpContext http) => http.Items["admin"] as User ?? throw new ApiProblem(401, "unauthorized", "Sign in to the web panel.");

    private static void SetCookie(HttpContext http, string token) =>
        http.Response.Cookies.Append(Cookie, token, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = http.Request.IsHttps, MaxAge = TimeSpan.FromHours(12) });

    public static void Map(WebApplication app)
    {
        app.MapGet("/admin/api/status", (Store store, ServerConfig config, ServerState state, HttpContext http) =>
        {
            var t = store.Totals();
            var admin = http.Items["admin"] as User;
            return new
            {
                needsSetup = store.NeedsSetup,
                signedIn = admin != null,
                username = admin?.Username,
                version = ServerState.Version,
                howItRuns = config.HowItRuns,
                dataFolder = admin != null ? config.DataFolder : null,
                port = config.Port,
                httpsPort = config.HttpsPort,
                running = store.Running,
                started = state.Started,
                requests = state.Requests,
                errors = state.Errors,
                users = t.Users,
                devices = t.Devices,
                contacts = t.Contacts,
                sharedBooks = t.Books,
                databaseBytes = admin != null ? t.Size : 0,
            };
        });

        app.MapPost("/admin/api/setup", (Credentials c, Store store, HttpContext http) =>
        {
            if (!store.NeedsSetup) throw new ApiProblem(409, "already_set_up", "This server already has an admin.");
            var user = store.CreateUser(c.Username ?? "", c.Password ?? "", admin: true);
            SetCookie(http, store.CreateAdminSession(user));
            return Results.NoContent();
        });

        app.MapPost("/admin/api/login", (Credentials c, Store store, HttpContext http) =>
        {
            var user = store.CheckLogin(c.Username ?? "", c.Password ?? "") ?? throw new ApiProblem(401, "wrong_password", "That username and password don't match.");
            if (!user.IsAdmin) throw new ApiProblem(403, "not_admin", "Only admins can use the web panel. Use the ContactHawk app to sync your contacts.");
            SetCookie(http, store.CreateAdminSession(user));
            store.Log("panel", user.Username, "Signed in to the web panel");
            return Results.NoContent();
        });

        app.MapPost("/admin/api/logout", (Store store, HttpContext http) =>
        {
            store.EndAdminSession(http.Request.Cookies[Cookie]);
            http.Response.Cookies.Delete(Cookie);
            return Results.NoContent();
        });

        // ----- Accounts -----

        app.MapGet("/admin/api/users", (Store store, HttpContext http) =>
        {
            Admin(http);
            var devices = store.Sessions();
            return store.Users().Select(u =>
            {
                var books = store.BooksFor(u.Id);
                return new
                {
                    id = u.Id, username = u.Username, isAdmin = u.IsAdmin, disabled = u.Disabled, created = u.Created, lastSeen = u.LastSeen,
                    contacts = books.FirstOrDefault(b => b.OwnerId == u.Id)?.Contacts ?? 0,
                    sharedBooks = books.Count(b => b.OwnerId == null),
                    devices = devices.Count(d => d.Username == u.Username),
                };
            });
        });

        app.MapPost("/admin/api/users", (NewUser n, Store store, HttpContext http) =>
        {
            var admin = Admin(http);
            var u = store.CreateUser(n.Username ?? "", n.Password ?? "", n.Admin);
            store.Log("panel", admin.Username, $"Created the account {u.Username}");
            return new { id = u.Id };
        });

        app.MapPost("/admin/api/users/{id:long}/password", (long id, NewPassword p, Store store, HttpContext http) =>
        {
            var admin = Admin(http);
            var u = store.FindUser(id) ?? throw new ApiProblem(404, "not_found", "No such account.");
            store.SetPassword(id, p.Password ?? "");
            store.Log("panel", admin.Username, $"Set a new password for {u.Username}");
            return Results.NoContent();
        });

        app.MapPost("/admin/api/users/{id:long}", (long id, UserChange ch, Store store, HttpContext http) =>
        {
            var admin = Admin(http);
            var u = store.FindUser(id) ?? throw new ApiProblem(404, "not_found", "No such account.");
            if (ch.Admin is bool a) store.SetAdmin(id, a);
            if (ch.Disabled is bool d)
            {
                if (d && id == admin.Id) throw new ApiProblem(400, "self", "You can't turn off your own account.");
                store.SetDisabled(id, d);
            }
            store.Log("panel", admin.Username, $"Changed the account {u.Username}");
            return Results.NoContent();
        });

        app.MapDelete("/admin/api/users/{id:long}", (long id, Store store, HttpContext http) =>
        {
            var admin = Admin(http);
            if (id == admin.Id) throw new ApiProblem(400, "self", "You can't delete your own account here.");
            store.DeleteUser(id);
            return Results.NoContent();
        });

        // ----- Devices -----

        app.MapGet("/admin/api/devices", (Store store, HttpContext http) =>
        {
            Admin(http);
            return store.Sessions().Select(s => new { id = s.Id, name = s.Name, platform = s.Platform, version = s.Version, lastSeen = s.LastSeen, username = s.Username });
        });

        app.MapDelete("/admin/api/devices/{id}", (string id, Store store, HttpContext http) =>
        {
            var admin = Admin(http);
            if (!store.DeleteSession(id)) throw new ApiProblem(404, "not_found", "No such device.");
            store.Log("panel", admin.Username, "Signed out a device");
            return Results.NoContent();
        });

        // ----- Shared address books -----

        app.MapGet("/admin/api/books", (Store store, HttpContext http) => { Admin(http); return store.SharedBooks(); });

        app.MapPost("/admin/api/books", (BookName b, Store store, HttpContext http) =>
        {
            var admin = Admin(http);
            string id = store.CreateSharedBook(b.Name ?? "");
            store.SetMember(id, admin.Id, true);
            return new { id };
        });

        app.MapPut("/admin/api/books/{id}", (string id, BookName b, Store store, HttpContext http) => { Admin(http); store.RenameBook(id, b.Name ?? ""); return Results.NoContent(); });

        app.MapDelete("/admin/api/books/{id}", (string id, Store store, HttpContext http) => { Admin(http); store.DeleteSharedBook(id); return Results.NoContent(); });

        app.MapPost("/admin/api/books/{id}/members", (string id, Membership m, Store store, HttpContext http) =>
        {
            var admin = Admin(http);
            var u = store.FindUser(m.UserId) ?? throw new ApiProblem(404, "not_found", "No such account.");
            store.SetMember(id, m.UserId, m.Member, m.CanEdit);
            store.Log("panel", admin.Username, m.Member ? $"Gave {u.Username} {(m.CanEdit ? "edit" : "view-only")} access to a shared address book" : $"Removed {u.Username} from a shared address book");
            return Results.NoContent();
        });

        // ----- Server -----

        app.MapGet("/admin/api/activity", (Store store, HttpContext http) => { Admin(http); return store.Activity(); });
        app.MapGet("/admin/api/logs", (LogBuffer logs, HttpContext http) => { Admin(http); return logs.Lines(); });

        app.MapPost("/admin/api/running", (RunningChange r, Store store, HttpContext http) =>
        {
            var admin = Admin(http);
            store.Running = r.Running;
            store.Log("panel", admin.Username, r.Running ? "Started syncing" : "Paused syncing");
            return Results.NoContent();
        });

        app.MapGet("/admin/api/backup", (Store store, HttpContext http) =>
        {
            Admin(http);
            string path = Path.Combine(Path.GetTempPath(), $"contacthawk-backup-{Guid.NewGuid():N}.db");
            store.Backup(path);
            var bytes = File.ReadAllBytes(path);
            File.Delete(path);
            return Results.File(bytes, "application/octet-stream", $"ContactHawk Server backup {DateTime.Now:yyyy-MM-dd}.db");
        });
    }
}
