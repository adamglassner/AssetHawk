using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Windows.Threading;
using AssetHawk.Sync;

namespace AssetHawk.Services;

/// <summary>
/// AssetHawk Server (optional): signs in, then keeps this PC's list and the server's in step: a couple of seconds after
/// each change, every 30 seconds, and when asked. Everything works offline; changes wait until the server answers.
/// </summary>
public static class SyncService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromSeconds(30) };
    private static readonly DispatcherTimer Soon = new() { Interval = TimeSpan.FromSeconds(2) };
    private static bool _busy, _again;

    public static bool Connected => AssetStore.Tracking && !string.IsNullOrEmpty(App.Settings.ServerUrl);

    /// <summary>The account on the server is view-only: AssetHawk doesn't let it change anything.</summary>
    public static bool ReadOnly => Connected && !App.Settings.ServerCanEdit;

    public static bool Busy => _busy;

    /// <summary>The last problem talking to the server (null when the last sync worked).</summary>
    public static string? LastError { get; private set; }

    public static event EventHandler? StatusChanged;

    private static void Raise() => StatusChanged?.Invoke(null, EventArgs.Empty);

    public static void Start()
    {
        Timer.Tick += async (_, _) => await SyncNowAsync();
        Soon.Tick += async (_, _) => { Soon.Stop(); await SyncNowAsync(); };
        AssetStore.Changed += (_, _) =>
        {
            if (Connected && AssetStore.SyncInfo.HasChanges && !_busy) { Soon.Stop(); Soon.Start(); }
        };
        if (Connected)
        {
            Timer.Start();
            Soon.Start();
        }
    }

    private static string Token => Encoding.UTF8.GetString(KeyProtector.RecallKey(App.Settings.ServerToken) ?? []);

    public static string Normalize(string url)
    {
        url = url.Trim().TrimEnd('/');
        if (url.Length > 0 && !url.Contains("://")) url = "http://" + url;
        // "assets-pc" means the server's own port; an https address (a reverse proxy) keeps its default port.
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "http" && u.IsDefaultPort && !url[(url.IndexOf("://") + 3)..].Split('/')[0].Contains(':'))
            url = $"http://{u.Host}:{Protocol.DefaultPort}{u.AbsolutePath.TrimEnd('/')}";
        return url;
    }

    private static async Task<T> Read<T>(HttpResponseMessage r)
    {
        if (r.IsSuccessStatusCode) return (await r.Content.ReadFromJsonAsync<T>(Protocol.Json))!;
        ErrorResponse? e = null;
        try { e = await r.Content.ReadFromJsonAsync<ErrorResponse>(Protocol.Json); } catch { /* not JSON */ }
        throw new SyncException(e?.Error ?? "http_" + (int)r.StatusCode, e?.Message ?? $"The server answered {(int)r.StatusCode} {r.ReasonPhrase}.");
    }

    /// <summary>Checks the address and the account, then signs this PC in. Returns the server's whole list (for the
    /// first-time choice). Nothing is saved until <see cref="Finish"/>.</summary>
    public static async Task<(string Url, LoginResponse Login, SyncResponse Everything)> SignInAsync(string url, string user, string password)
    {
        url = Normalize(url);
        ServerInfo info;
        try { info = await Read<ServerInfo>(await Http.GetAsync(url + "/api/v1/info")); }
        catch (HttpRequestException ex) { throw new SyncException("unreachable", $"Couldn't reach {url}. Check the address, that the server is running, and that port {new Uri(url).Port} is open. ({ex.Message})"); }
        catch (TaskCanceledException) { throw new SyncException("unreachable", $"{url} didn't answer in time."); }
        catch (System.Text.Json.JsonException) { throw new SyncException("not_assethawk", $"{url} isn't an AssetHawk Server."); }
        if (info.App != "AssetHawk Server") throw new SyncException("not_assethawk", $"{url} is {info.App}, not AssetHawk Server.");
        if (info.NeedsSetup) throw new SyncException("needs_setup", "This server isn't set up yet. Open its web panel in a browser and create the first account.");
        var login = await Read<LoginResponse>(await Http.PostAsJsonAsync(url + "/api/v1/login",
            new LoginRequest(user.Trim(), password, Environment.MachineName, "Windows", App.VersionText), Protocol.Json));
        var req = new HttpRequestMessage(HttpMethod.Post, url + "/api/v1/sync") { Content = JsonContent.Create(new SyncRequest(0, []), options: Protocol.Json) };
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", login.Token);
        var everything = await Read<SyncResponse>(await Http.SendAsync(req));
        return (url, login, everything);
    }

    /// <summary>Saves the sign-in (after the first-time choice was made) and starts syncing.</summary>
    public static void Finish(string url, LoginResponse login)
    {
        App.Settings.ServerUrl = url;
        App.Settings.ServerUser = login.Username;
        App.Settings.ServerToken = KeyProtector.RememberKey(Encoding.UTF8.GetBytes(login.Token));
        App.Settings.ServerCanEdit = login.CanEdit;
        App.Settings.LastSync = DateTime.Now;
        App.Settings.Save();
        LastError = null;
        Timer.Start();
        Raise();
    }

    /// <summary>Signs this PC out of the server. The list stays on this PC.</summary>
    public static async Task DisconnectAsync()
    {
        string url = App.Settings.ServerUrl ?? "", token = Token;
        try
        {
            var req = new HttpRequestMessage(HttpMethod.Post, url + "/api/v1/logout");
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            await Http.SendAsync(req);
        }
        catch { /* offline: the server forgets the PC when an admin signs it out */ }
        Timer.Stop();
        App.Settings.ServerToken = null;
        App.Settings.LastSync = null;
        App.Settings.Save();
        AssetStore.StopTracking();
        LastError = null;
        Raise();
    }

    private static Task? _running;

    /// <summary>Sends this PC's changes and brings in everyone else's. Safe to call any time: while a sync is running,
    /// this waits for it (and it runs once more, to pick up anything new).</summary>
    public static async Task SyncNowAsync()
    {
        if (!Connected) return;
        if (_running != null)
        {
            _again = true;
            await _running;
            return;
        }
        _running = RunAsync();
        try { await _running; }
        finally { _running = null; }
    }

    private static async Task RunAsync()
    {
        _busy = true;
        Raise();
        try
        {
            do
            {
                _again = false;
                var changes = App.Settings.ServerCanEdit ? AssetStore.BuildChanges() : new List<SyncRecord>();
                var req = new HttpRequestMessage(HttpMethod.Post, App.Settings.ServerUrl + "/api/v1/sync")
                {
                    Content = JsonContent.Create(new SyncRequest(AssetStore.SyncInfo.Cursor, changes), options: Protocol.Json),
                };
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Token);
                SyncResponse res;
                try
                {
                    res = await Read<SyncResponse>(await Http.SendAsync(req));
                }
                catch
                {
                    AssetStore.SyncFailed();
                    throw;
                }
                int turnedDown = AssetStore.ApplyServer(changes, res);
                if (App.Settings.ServerCanEdit != res.CanEdit) App.Settings.ServerCanEdit = res.CanEdit;
                App.Settings.LastSync = DateTime.Now;
                App.Settings.Save();
                LastError = null;
                if (turnedDown > 0 && res.CanEdit)
                    Toaster.Show(turnedDown == 1 ? "Someone else changed that asset first, so their version was kept." : $"Someone else changed {turnedDown} of those assets first, so their versions were kept.");
            } while (_again);
        }
        catch (SyncException ex) when (ex.Code is "signed_out")
        {
            LastError = "This PC was signed out of the server. Connect again in Settings.";
            Timer.Stop();
            App.Settings.ServerToken = null;
            App.Settings.Save();
        }
        catch (SyncException ex) { LastError = ex.Message; }
        catch (HttpRequestException) { LastError = "Can't reach the server right now. Changes are kept on this PC and sent when it's back."; }
        catch (TaskCanceledException) { LastError = "The server didn't answer in time. Changes are kept on this PC and sent when it's back."; }
        catch (Exception ex) { LastError = "Sync problem: " + ex.Message; }
        finally
        {
            _busy = false;
            // Changes made while the request was out go a moment later.
            if (Connected && AssetStore.SyncInfo.HasChanges && App.Settings.ServerCanEdit && LastError == null) { Soon.Stop(); Soon.Start(); }
            Raise();
        }
    }
}

public sealed class SyncException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
