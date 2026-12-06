namespace ContactHawk.Server;

/// <summary>
/// Settings that need a restart, from environment variables (CH_*) or appsettings.json ("ContactHawk" section):
/// CH_DATA (data folder), CH_PORT (default 8592), CH_HTTPS_PORT + CH_HTTPS_CERT + CH_HTTPS_CERT_PASSWORD (optional),
/// CH_ADMIN_USERNAME + CH_ADMIN_PASSWORD (create the first admin without the setup page).
/// </summary>
public sealed class ServerConfig
{
    public string DataFolder { get; init; } = "";
    public int Port { get; init; } = Sync.Protocol.DefaultPort;
    public int? HttpsPort { get; init; }
    public string? HttpsCertificate { get; init; }
    public string? HttpsCertificatePassword { get; init; }
    public string? BootstrapAdmin { get; init; }
    public string? BootstrapPassword { get; init; }
    public bool InContainer { get; init; }
    public bool AsService { get; init; }

    public static ServerConfig From(IConfiguration c)
    {
        string? Get(string env, string key) => Environment.GetEnvironmentVariable(env) is { Length: > 0 } v ? v : c[$"ContactHawk:{key}"];
        bool container = Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true";
        string data = Get("CH_DATA", "DataFolder") ?? (container ? "/data" : Path.Combine(AppContext.BaseDirectory, "data"));
        return new ServerConfig
        {
            DataFolder = Path.IsPathRooted(data) ? data : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, data)),
            Port = int.TryParse(Get("CH_PORT", "Port"), out int p) ? p : Sync.Protocol.DefaultPort,
            HttpsPort = int.TryParse(Get("CH_HTTPS_PORT", "HttpsPort"), out int hp) ? hp : null,
            HttpsCertificate = Get("CH_HTTPS_CERT", "HttpsCertificate"),
            HttpsCertificatePassword = Get("CH_HTTPS_CERT_PASSWORD", "HttpsCertificatePassword"),
            BootstrapAdmin = Get("CH_ADMIN_USERNAME", "AdminUsername"),
            BootstrapPassword = Get("CH_ADMIN_PASSWORD", "AdminPassword"),
            InContainer = container,
            AsService = Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService()
                        || Microsoft.Extensions.Hosting.Systemd.SystemdHelpers.IsSystemdService(),
        };
    }

    public string HowItRuns => InContainer ? "Docker" : AsService ? (OperatingSystem.IsWindows() ? "Windows service" : "systemd service") : "Standalone";
}
