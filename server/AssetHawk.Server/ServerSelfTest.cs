using System.Net;
using System.Net.Http.Json;
using AssetHawk.Sync;

namespace AssetHawk.Server;

/// <summary><c>AssetHawkServer --self-test</c>: runs the server on a spare port with a throwaway data folder and checks
/// setup, accounts, sync (including conflicts, deletes, statuses and the master password record), view-only accounts,
/// refusing unencrypted keys, pausing and the web panel. Prints PASS/FAIL lines; the exit code is the number of failures.</summary>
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
        r.Headers.Add("X-AssetHawk", "admin");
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

    private static Task<HttpResponseMessage> PostSync(HttpClient device, long cursor, params SyncRecord[] changes) =>
        device.PostAsJsonAsync("/api/v1/sync", new SyncRequest(cursor, [.. changes]), Protocol.Json);

    private static async Task<SyncResponse> Sync(HttpClient device, long cursor, params SyncRecord[] changes) =>
        await Json<SyncResponse>(await PostSync(device, cursor, changes));

    private static SyncRecord Asset(string id, string model, long baseRev = 0, bool deleted = false, string key = "") =>
        new(Protocol.KindAsset, id, 0, baseRev, deleted, DateTime.UtcNow,
            deleted ? null : $$"""{"Id":"{{id}}","FirstName":"Maya","LastName":"Chen","Email":"maya@example.com","Type":"Laptop","Status":"In use","Manufacturer":"Dell","Model":"{{model}}","Serial":"SN-{{id}}","RecoveryKeyProtected":"{{key}}"}""");

    private static async Task<string> Login(string user, string password, string device)
    {
        using var c = Client();
        var r = await Json<LoginResponse>(await c.PostAsJsonAsync("/api/v1/login", new LoginRequest(user, password, device, "Windows", "test"), Protocol.Json));
        return r.Token;
    }

    public static async Task<int> RunAsync(string baseUrl)
    {
        _base = baseUrl;
        Console.WriteLine($"AssetHawk Server {ServerState.Version} self-test");
        var cookies = new CookieContainer();
        using var panel = Client(cookies);
        string aliceToken = "", alice2Token = "", viewerToken = "";
        long aliceCursor = 0;

        await Check("info says it needs setup", async () =>
        {
            using var c = Client();
            var info = await Json<ServerInfo>(await c.GetAsync("/api/v1/info"));
            Expect(info.App == "AssetHawk Server" && info.NeedsSetup && info.Protocol == Protocol.Version, "unexpected info");
        });

        await Check("signing in before setup is refused", async () =>
        {
            using var c = Client();
            var r = await c.PostAsJsonAsync("/api/v1/login", new LoginRequest("x", "y", "PC", "Windows", "test"), Protocol.Json);
            Expect(r.StatusCode == HttpStatusCode.Conflict, $"got {(int)r.StatusCode}");
        });

        await Check("web panel page", async () =>
        {
            using var c = Client();
            string html = await c.GetStringAsync("/");
            Expect(html.Contains("AssetHawk Server"), "panel html missing");
            Expect((await c.GetAsync("/logo.png")).IsSuccessStatusCode, "logo missing");
        });

        await Check("set up the first admin (weak password refused)", async () =>
        {
            var weak = await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/setup", new { username = "alice", password = "short" }));
            Expect(weak.StatusCode == HttpStatusCode.BadRequest, "weak password accepted");
            var ok = await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/setup", new { username = "alice", password = "alice-password-1" }));
            Expect(ok.IsSuccessStatusCode, $"setup failed: {(int)ok.StatusCode}");
            var again = await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/setup", new { username = "eve", password = "eve-password-1" }));
            Expect(again.StatusCode == HttpStatusCode.Conflict, "setup ran twice");
        });

        await Check("panel changes need the X-AssetHawk header", async () =>
        {
            var r = await panel.PostAsJsonAsync("/admin/api/users", new { username = "bob", password = "bob-password-1" });
            Expect(r.StatusCode == HttpStatusCode.BadRequest, $"got {(int)r.StatusCode}");
        });

        await Check("panel: add an editor and a view-only account", async () =>
        {
            Expect((await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/users", new { username = "bob", password = "bob-password-1" }))).IsSuccessStatusCode, "bob");
            Expect((await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/users", new { username = "vic", password = "vic-password-1", readOnly = true }))).IsSuccessStatusCode, "vic");
            var users = await Json<List<Dictionary<string, object>>>(await panel.GetAsync("/admin/api/users"));
            Expect(users.Count == 3, $"{users.Count} users");
        });

        await Check("sign in (wrong password refused)", async () =>
        {
            using var c = Client();
            var bad = await c.PostAsJsonAsync("/api/v1/login", new LoginRequest("alice", "nope-nope-1", "PC", "Windows", "test"), Protocol.Json);
            Expect(bad.StatusCode == HttpStatusCode.Unauthorized, "wrong password accepted");
            aliceToken = await Login("alice", "alice-password-1", "Alice's laptop");
            alice2Token = await Login("bob", "bob-password-1", "Bob's desktop");
            viewerToken = await Login("vic", "vic-password-1", "Front desk");
        });

        await Check("sync without signing in is refused", async () =>
        {
            using var c = Client();
            var r = await PostSync(c, 0);
            Expect(r.StatusCode == HttpStatusCode.Unauthorized, $"got {(int)r.StatusCode}");
        });

        await Check("upload assets, statuses and the master password record", async () =>
        {
            using var a = Device(aliceToken);
            var res = await Sync(a, 0,
                Asset("a1", "Latitude 7440", key: "mp:SEALED-1"),
                Asset("a2", "OptiPlex 7010"),
                new SyncRecord(Protocol.KindSettings, Protocol.StatusesId, 0, 0, false, DateTime.UtcNow, """["Loaner"]"""),
                new SyncRecord(Protocol.KindVault, Protocol.VaultId, 0, 0, false, DateTime.UtcNow, """{"Salt":"c2FsdA==","Iterations":600000,"Check":"x"}"""));
            Expect(res.Conflicts.Count == 0 && res.Records.Count == 4 && res.CanEdit, $"{res.Records.Count} records, {res.Conflicts.Count} conflicts");
            aliceCursor = res.Cursor;
        });

        await Check("another PC gets everything", async () =>
        {
            using var b = Device(alice2Token);
            var res = await Sync(b, 0);
            Expect(res.Records.Count(r => r.Kind == Protocol.KindAsset) == 2, "assets missing");
            Expect(res.Records.Any(r => r.Kind == Protocol.KindVault) && res.Records.Any(r => r.Kind == Protocol.KindSettings), "vault or statuses missing");
            Expect(res.Records.First(r => r.Id == "a1").Data!.Contains("mp:SEALED-1"), "sealed key not passed through");
        });

        await Check("edits, conflicts and deletes", async () =>
        {
            using var a = Device(aliceToken);
            using var b = Device(alice2Token);
            var all = await Sync(b, 0);
            long rev = all.Records.First(r => r.Id == "a2").Rev;
            var first = await Sync(b, all.Cursor, Asset("a2", "OptiPlex 7020", baseRev: rev));
            Expect(first.Conflicts.Count == 0, "first edit refused");
            var stale = await Sync(a, aliceCursor, Asset("a2", "OptiPlex 9999", baseRev: rev));
            Expect(stale.Conflicts.Contains("a2"), "a stale edit wasn't refused");
            Expect(stale.Records.First(r => r.Id == "a2").Data!.Contains("OptiPlex 7020"), "the newer version wasn't sent back");
            long rev2 = stale.Records.First(r => r.Id == "a2").Rev;
            var del = await Sync(a, stale.Cursor, Asset("a2", "", baseRev: rev2, deleted: true));
            Expect(del.Conflicts.Count == 0 && del.Records.Any(r => r.Id == "a2" && r.Deleted), "delete didn't go through");
            aliceCursor = del.Cursor;
            var later = await Sync(b, first.Cursor);
            Expect(later.Records.Any(r => r.Id == "a2" && r.Deleted), "the other PC didn't hear about the delete");
        });

        await Check("unencrypted (DPAPI) recovery keys are refused", async () =>
        {
            using var a = Device(aliceToken);
            var r = await PostSync(a, aliceCursor, Asset("a3", "X1", key: "dpapi:AAAA"));
            Expect(r.StatusCode == HttpStatusCode.BadRequest, $"got {(int)r.StatusCode}");
        });

        await Check("view-only accounts can read but not change", async () =>
        {
            using var v = Device(viewerToken);
            var res = await Sync(v, 0, Asset("v1", "Sneaky"));
            Expect(!res.CanEdit && res.Conflicts.Contains("v1"), "a view-only change was saved");
            Expect(res.Records.Any(r => r.Id == "a1") && !res.Records.Any(r => r.Id == "v1"), "view-only list wrong");
        });

        await Check("panel: assets list without keys", async () =>
        {
            string json = await (await panel.GetAsync("/admin/api/assets")).Content.ReadAsStringAsync();
            Expect(json.Contains("Latitude 7440") && !json.Contains("SEALED"), "assets list wrong or shows keys");
            var status = await Json<Dictionary<string, object>>(await panel.GetAsync("/admin/api/status"));
            Expect(status["assets"].ToString() == "1" && status["masterPassword"].ToString() == "True", "status totals wrong: " + string.Join(", ", status.Select(kv => $"{kv.Key}={kv.Value}")));
        });

        await Check("pause and resume syncing", async () =>
        {
            Expect((await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/running", new { running = false }))).IsSuccessStatusCode, "pause");
            using var a = Device(aliceToken);
            Expect((await PostSync(a, aliceCursor)).StatusCode == HttpStatusCode.ServiceUnavailable, "sync while paused");
            Expect((await panel.SendAsync(Admin(HttpMethod.Post, "/admin/api/running", new { running = true }))).IsSuccessStatusCode, "resume");
            Expect((await PostSync(a, aliceCursor)).IsSuccessStatusCode, "sync after resume");
        });

        await Check("non-admins can't use the panel", async () =>
        {
            using var c = Client();
            var r = await c.SendAsync(Admin(HttpMethod.Post, "/admin/api/login", new { username = "bob", password = "bob-password-1" }));
            Expect(r.StatusCode == HttpStatusCode.Forbidden, $"got {(int)r.StatusCode}");
            var users = await c.GetAsync("/admin/api/users");
            Expect(users.StatusCode == HttpStatusCode.Unauthorized, "users without signing in");
        });

        await Check("panel: devices, activity, logs, backup", async () =>
        {
            var devices = await Json<List<Dictionary<string, object>>>(await panel.GetAsync("/admin/api/devices"));
            Expect(devices.Count == 3, $"{devices.Count} devices");
            Expect((await panel.GetAsync("/admin/api/activity")).IsSuccessStatusCode, "activity");
            Expect((await panel.GetAsync("/admin/api/logs")).IsSuccessStatusCode, "logs");
            var backup = await panel.GetAsync("/admin/api/backup");
            Expect(backup.IsSuccessStatusCode && (await backup.Content.ReadAsByteArrayAsync()).Length > 1000, "backup");
        });

        await Check("sign out a PC", async () =>
        {
            using var a = Device(alice2Token);
            Expect((await a.PostAsync("/api/v1/logout", null)).IsSuccessStatusCode, "logout");
            Expect((await PostSync(a, 0)).StatusCode == HttpStatusCode.Unauthorized, "still signed in");
        });

        Console.WriteLine(_failures == 0 ? "All server checks passed." : $"{_failures} server check(s) failed.");
        return _failures;
    }
}
