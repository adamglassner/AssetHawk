using System.Text.Json;
using System.Text.Json.Serialization;
using AssetHawk.Server;
using AssetHawk.Sync;

// AssetHawk Server: the sync API the app uses (/api/v1) and a web panel to run it (/).

// `--healthcheck`: used by Docker's HEALTHCHECK (the image has no curl). Exit 0 when the server answers.
if (args.Contains("--healthcheck"))
{
    int port = int.TryParse(Environment.GetEnvironmentVariable("AH_PORT"), out int hp) ? hp : Protocol.DefaultPort;
    try
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        return (await http.GetAsync($"http://127.0.0.1:{port}/api/v1/info")).IsSuccessStatusCode ? 0 : 1;
    }
    catch { return 1; }
}

// `--self-test`: starts on a spare port with a throwaway data folder, checks the API and the panel, exits
// with the number of failures. Used by CI.
bool selfTest = args.Contains("--self-test");
string? selfTestData = null;
if (selfTest)
{
    selfTestData = Path.Combine(Path.GetTempPath(), "assethawk-server-test-" + Guid.NewGuid().ToString("N")[..8]);
    Environment.SetEnvironmentVariable("AH_DATA", selfTestData);
    Environment.SetEnvironmentVariable("AH_PORT", "18594");
}

bool rootGiven = args.Any(a => a.StartsWith("--contentRoot", StringComparison.OrdinalIgnoreCase)) || Environment.GetEnvironmentVariable("ASPNETCORE_CONTENTROOT") != null;
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args.Where(a => a != "--self-test").ToArray(), ContentRootPath = rootGiven ? null : AppContext.BaseDirectory });
builder.Host.UseWindowsService(o => o.ServiceName = "AssetHawkServer");
builder.Host.UseSystemd();

var config = ServerConfig.From(builder.Configuration);
Directory.CreateDirectory(config.DataFolder);

builder.WebHost.ConfigureKestrel(k =>
{
    k.ListenAnyIP(config.Port);
    if (config.HttpsPort is int hp && !string.IsNullOrEmpty(config.HttpsCertificate))
        k.ListenAnyIP(hp, l => l.UseHttps(config.HttpsCertificate, config.HttpsCertificatePassword));
    k.Limits.MaxRequestBodySize = 32L * 1024 * 1024;
    k.AddServerHeader = false;
});

var logBuffer = new LogBuffer();
builder.Logging.AddProvider(logBuffer);
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.Hosting.Lifetime", LogLevel.Information);

builder.Services.AddSingleton(config);
builder.Services.AddSingleton(logBuffer);
builder.Services.AddSingleton<Store>();
builder.Services.AddSingleton<ServerState>();
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
});

var app = builder.Build();
var log = app.Services.GetRequiredService<ILogger<Program>>();

// Errors come back as { error, message } that the app and the panel can show
app.Use(async (http, next) =>
{
    var state = http.RequestServices.GetRequiredService<ServerState>();
    bool isApi = http.Request.Path.StartsWithSegments("/api");
    try
    {
        await next(http);
        if (isApi) state.Count(http.Response.StatusCode >= 500);
    }
    catch (ApiProblem p)
    {
        if (isApi) state.Count(false);
        await Problem(http, p.Status, p.Error, p.Message);
    }
    catch (BadHttpRequestException e)
    {
        if (isApi) state.Count(false);
        await Problem(http, e.StatusCode, "bad_request", "The request couldn't be read.");
    }
    catch (Exception e) when (!http.Response.HasStarted)
    {
        if (isApi) state.Count(true);
        log.LogError(e, "Error handling {Method} {Path}", http.Request.Method, http.Request.Path);
        await Problem(http, 500, "server_error", "Something went wrong on the server. The web panel's Logs page has details.");
    }
});

// Sync API: paused check and device sign-in (bearer token)
app.Use(async (http, next) =>
{
    var path = http.Request.Path;
    if (path.StartsWithSegments("/api/v1") && !path.StartsWithSegments("/api/v1/info") && !path.StartsWithSegments("/api/v1/login"))
    {
        var store = http.RequestServices.GetRequiredService<Store>();
        if (!store.Running)
            throw new ApiProblem(503, "paused", "Syncing is paused on this server right now. Your assets are safe on this PC; they'll sync when it's started again.");
        string? auth = http.Request.Headers.Authorization;
        if (auth != null && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && store.FindSession(auth[7..].Trim()) is Session s)
            http.Items["session"] = s;
    }
    await next(http);
});

// Web panel API: admin cookie, plus a custom header on changes (blocks cross-site form posts)
app.Use(async (http, next) =>
{
    if (http.Request.Path.StartsWithSegments("/admin/api"))
    {
        if (!HttpMethods.IsGet(http.Request.Method) && http.Request.Headers["X-AssetHawk"] != "admin")
            throw new ApiProblem(400, "bad_request", "Missing X-AssetHawk header.");
        if (http.RequestServices.GetRequiredService<Store>().AdminSession(http.Request.Cookies[AdminApi.Cookie]) is User admin)
            http.Items["admin"] = admin;
    }
    await next(http);
});

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache" });

ClientApi.Map(app);
AdminApi.Map(app);
app.MapFallback(async http =>
{
    if (http.Request.Path.StartsWithSegments("/api") || http.Request.Path.StartsWithSegments("/admin/api"))
        await Problem(http, 404, "not_found", "No such endpoint.");
    else
        await http.Response.SendFileAsync(Path.Combine(app.Environment.WebRootPath, "index.html"));
});

// First admin from AH_ADMIN_USERNAME / AH_ADMIN_PASSWORD (otherwise the web panel asks)
var store0 = app.Services.GetRequiredService<Store>();
if (store0.NeedsSetup && !string.IsNullOrEmpty(config.BootstrapAdmin) && !string.IsNullOrEmpty(config.BootstrapPassword))
{
    store0.CreateUser(config.BootstrapAdmin, config.BootstrapPassword, admin: true);
    log.LogInformation("Created admin account {Admin} from the environment", config.BootstrapAdmin);
}

app.Lifetime.ApplicationStarted.Register(() =>
{
    log.LogInformation("AssetHawk Server {Version} ({How}), data in {Folder}", ServerState.Version, config.HowItRuns, config.DataFolder);
    log.LogInformation("Web panel and sync: http://localhost:{Port}/{Https}", config.Port, config.HttpsPort is int p ? $" and https on port {p}" : "");
    if (store0.NeedsSetup) log.LogWarning("No accounts yet: open the web panel to create the first admin");
});

if (selfTest)
{
    int failures;
    try
    {
        await app.StartAsync();
        failures = await ServerSelfTest.RunAsync($"http://127.0.0.1:{config.Port}");
        await app.StopAsync();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"::error::Server self-test crashed: {ex.GetType().Name}: {ex.Message.Replace("\n", " ")}");
        Console.WriteLine(ex);
        failures = 99;
    }
    foreach (var line in logBuffer.Lines().Take(20)) Console.WriteLine(line);
    try { Directory.Delete(selfTestData!, true); } catch { }
    return failures;
}

await app.RunAsync();
return 0;

static Task Problem(HttpContext http, int status, string error, string message)
{
    if (http.Response.HasStarted) return Task.CompletedTask;
    http.Response.Clear();
    http.Response.StatusCode = status;
    return http.Response.WriteAsJsonAsync(new ErrorResponse(error, message));
}

public partial class Program { }
