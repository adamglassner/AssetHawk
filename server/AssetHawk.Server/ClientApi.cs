using AssetHawk.Sync;

namespace AssetHawk.Server;

/// <summary>The API the AssetHawk app syncs with (/api/v1). See AssetHawk.Sync.Protocol.</summary>
public static class ClientApi
{
    public static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();

    public static Session Me(HttpContext http) =>
        http.Items["session"] as Session ?? throw new ApiProblem(401, "signed_out", "This PC was signed out of the server. Sign in again in Settings.");

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/v1/info", (Store store) =>
            new ServerInfo("AssetHawk Server", ServerState.Version, Protocol.Version, store.NeedsSetup, store.Running));

        app.MapPost("/api/v1/login", (LoginRequest req, Store store, HttpContext http) =>
        {
            if (store.NeedsSetup) throw new ApiProblem(409, "needs_setup", "This server isn't set up yet. Open its web panel to create the first account.");
            var user = store.CheckLogin(req.Username ?? "", req.Password ?? "")
                ?? throw new ApiProblem(401, "wrong_password", "That username and password don't match an account on this server.");
            var (token, id) = store.CreateSession(user, req.DeviceName ?? "PC", req.Platform ?? "", req.AppVersion ?? "", Ip(http));
            return new LoginResponse(token, id, user.Username, user.IsAdmin, user.CanEdit);
        });

        app.MapPost("/api/v1/logout", (Store store, HttpContext http) =>
        {
            var me = Me(http);
            store.DeleteSession(me.Id);
            store.Log("sign-in", me.User.Username, $"Signed out on {me.DeviceName}");
            return Results.NoContent();
        });

        app.MapPost("/api/v1/sync", (SyncRequest req, Store store, HttpContext http) => Sync(req, store, Me(http).User));
    }

    /// <summary>Saves the sender's changes (unless someone saved a newer version first), then returns everything that
    /// changed since their cursor.</summary>
    public static SyncResponse Sync(SyncRequest req, Store store, User user)
    {
        var conflicts = new List<string>();
        int saved = 0;
        foreach (var ch in req.Changes ?? [])
        {
            bool known = ch.Kind == Protocol.KindAsset
                         || (ch.Kind == Protocol.KindSettings && ch.Id == Protocol.StatusesId)
                         || (ch.Kind == Protocol.KindVault && ch.Id == Protocol.VaultId);
            if (!known) continue;
            if (!user.CanEdit) { conflicts.Add(ch.Id); continue; }
            if (!ch.Deleted && ch.Data == null) throw new ApiProblem(400, "bad_request", "A change without data.");
            // Recovery keys only ever arrive sealed with the master password; refuse anything else.
            if (ch.Data != null && ch.Data.Contains("\"dpapi:", StringComparison.Ordinal))
                throw new ApiProblem(400, "unprotected_key", "A recovery key wasn't encrypted with the master password, so it wasn't sent.");
            if (store.Put(ch.Kind, ch.Id, ch.BaseRev, ch.Modified, ch.Deleted, ch.Data, user.Username) == null) conflicts.Add(ch.Id);
            else saved++;
        }
        long cursor = store.Seq();
        var records = store.Records(req.Cursor).Where(r => r.Seq <= cursor)
            .Select(r => new SyncRecord(r.Kind, r.Id, r.Seq, 0, r.Deleted, r.Modified, r.Data)).ToList();
        if (saved > 0) store.Log("sync", user.Username, $"Saved {saved} change{(saved == 1 ? "" : "s")}");
        return new SyncResponse(cursor, records, conflicts, user.CanEdit);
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
