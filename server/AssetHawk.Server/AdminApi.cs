using System.Text.Json;

namespace AssetHawk.Server;

public sealed record Credentials(string? Username, string? Password);
public sealed record NewUser(string? Username, string? Password, bool Admin, bool ReadOnly = false);
public sealed record UserChange(bool? Admin, bool? Disabled, bool? ReadOnly);
public sealed record NewPassword(string? Password);
public sealed record RunningChange(bool Running);

/// <summary>The web panel's API (/admin/api): set up, sign in, accounts, devices, a read-only look at the asset list,
/// activity, logs, pausing sync and backups. Admin accounts sign in to the panel with their normal username and
/// password. Recovery keys are never shown here: the server only has them encrypted with the master password.</summary>
public static class AdminApi
{
    public const string Cookie = "ah_admin";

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
                assets = admin != null ? t.Assets : 0,
                masterPassword = t.MasterPassword,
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
            if (!user.IsAdmin) throw new ApiProblem(403, "not_admin", "Only admins can use the web panel. Use the AssetHawk app to work with the asset list.");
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
            return store.Users().Select(u => new
            {
                id = u.Id, username = u.Username, isAdmin = u.IsAdmin, readOnly = u.ReadOnly && !u.IsAdmin, disabled = u.Disabled,
                created = u.Created, lastSeen = u.LastSeen, devices = devices.Count(d => d.Username == u.Username),
            });
        });

        app.MapPost("/admin/api/users", (NewUser n, Store store, HttpContext http) =>
        {
            var admin = Admin(http);
            var u = store.CreateUser(n.Username ?? "", n.Password ?? "", n.Admin, n.ReadOnly);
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
            if (ch.ReadOnly is bool r) store.SetReadOnly(id, r);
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

        // ----- The asset list (read-only, never with keys) -----

        app.MapGet("/admin/api/assets", (Store store, HttpContext http) =>
        {
            Admin(http);
            var list = new List<object>();
            foreach (var r in store.Records(0, Sync.Protocol.KindAsset, includeDeleted: false))
            {
                try
                {
                    using var doc = JsonDocument.Parse(r.Data ?? "{}");
                    var e = doc.RootElement;
                    string S(string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                    list.Add(new
                    {
                        id = r.Id,
                        name = $"{S("FirstName")} {S("LastName")}".Trim(),
                        email = S("Email"), type = S("Type"), status = S("Status"),
                        manufacturer = S("Manufacturer"), model = S("Model"), serial = S("Serial"), assetTag = S("AssetTag"),
                        encryption = S("Encryption"), hasKey = S("RecoveryKeyProtected").Length > 0,
                        modified = r.Modified, by = r.By,
                    });
                }
                catch (JsonException) { /* skip a damaged record */ }
            }
            return list;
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
            string path = Path.Combine(Path.GetTempPath(), $"assethawk-backup-{Guid.NewGuid():N}.db");
            store.Backup(path);
            var bytes = File.ReadAllBytes(path);
            File.Delete(path);
            return Results.File(bytes, "application/octet-stream", $"AssetHawk Server backup {DateTime.Now:yyyy-MM-dd}.db");
        });
    }
}
