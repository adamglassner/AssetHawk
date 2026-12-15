namespace AssetHawk.Server;

/// <summary>
/// Settings that need a restart, from environment variables (AH_*) or appsettings.json ("AssetHawk" section):
/// AH_DATA (data folder), AH_PORT (default 8594), AH_HTTPS_PORT + AH_HTTPS_CERT + AH_HTTPS_CERT_PASSWORD (optional),
/// AH_ADMIN_USERNAME + AH_ADMIN_PASSWORD (create the first admin without the setup page).
/// </summary>
public sealed class ServerConfig
{
    public string DataFolder { get; init; } = "";
    public int Port { get; init; } = AssetHawk.Sync.Protocol.DefaultPort;
    public int? HttpsPort { get; init; }
    public string? HttpsCertificate { get; init; }
    public string? HttpsCertificatePassword { get; init; }
    public string? BootstrapAdmin { get; init; }
    public string? BootstrapPassword { get; init; }
    public bool InContainer { get; init; }
    public bool AsService { get; init; }

    public static ServerConfig From(IConfiguration c)
    {
        string? Get(string env, string key) => Environment.GetEnvironmentVariable(env) is { Length: > 0 } v ? v : c[$"AssetHawk:{key}"];
        bool container = Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true";
        string data = Get("AH_DATA", "DataFolder") ?? (container ? "/data" : Path.Combine(AppContext.BaseDirectory, "data"));
        return new ServerConfig
        {
            DataFolder = Path.IsPathRooted(data) ? data : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, data)),
            Port = int.TryParse(Get("AH_PORT", "Port"), out int p) ? p : AssetHawk.Sync.Protocol.DefaultPort,
            HttpsPort = int.TryParse(Get("AH_HTTPS_PORT", "HttpsPort"), out int hp) ? hp : null,
            HttpsCertificate = Get("AH_HTTPS_CERT", "HttpsCertificate"),
            HttpsCertificatePassword = Get("AH_HTTPS_CERT_PASSWORD", "HttpsCertificatePassword"),
            BootstrapAdmin = Get("AH_ADMIN_USERNAME", "AdminUsername"),
            BootstrapPassword = Get("AH_ADMIN_PASSWORD", "AdminPassword"),
            InContainer = container,
            AsService = Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService()
                        || Microsoft.Extensions.Hosting.Systemd.SystemdHelpers.IsSystemdService(),
        };
    }

    public string HowItRuns => InContainer ? "Docker" : AsService ? (OperatingSystem.IsWindows() ? "Windows service" : "systemd service") : "Standalone";
}
