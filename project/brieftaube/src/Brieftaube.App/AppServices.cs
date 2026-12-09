using System.Diagnostics;
using System.Reflection;
using Brieftaube.Core.Auth;
using Brieftaube.Core.GitHub;
using Brieftaube.Core.Platform;
using Brieftaube.Core.Storage;
using Brieftaube.Core.Sync;

namespace Brieftaube.App;

/// <summary>Verdrahtung des Kerns für den angemeldeten Windows-Benutzer.</summary>
public sealed class AppServices : IDisposable
{
    public const string ProductName = AppIdentity.DisplayName;
    private readonly HttpClient _http;

    public AppServices() : this(AppPaths.ForCurrentUser(), new CredentialManagerTokenStore())
    {
    }

    /// <summary>Verdrahtung mit eigenen Orten und Anmeldespeicher; die Vorschau nutzt das für isolierte synthetische Daten.</summary>
    internal AppServices(AppPaths paths, ITokenStore tokens)
    {
        Paths = paths;
        Directory.CreateDirectory(Paths.DataDirectory);
        Log = new FileLog(Paths.LogFile);
        SettingsStore = new SettingsStore(Paths.SettingsFile);
        Settings = SettingsStore.Load();
        Version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0";
        UserAgent = $"{AppIdentity.Id}/{Version}";
        // Kein Gesamt-Timeout: große Installer dürfen länger laden; Verbindungsaufbau und Abbruch regelt der Handler.
        _http = new HttpClient(GitHubApi.CreateHandler()) { Timeout = Timeout.InfiniteTimeSpan };
        var clientId = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "GitHubClientId")?.Value;
        var deviceFlow = string.IsNullOrWhiteSpace(clientId) ? null : new DeviceFlowClient(_http, clientId.Trim(), UserAgent);
        Auth = new AuthService(tokens, Log, deviceFlow);
        Cache = new FileResponseCache(Paths.CacheFile, Log);
        StateStore = new StateStore(Paths.StateFile, Log);
        Api = new GitHubApi(_http, Auth, Cache, Log, UserAgent);
        Engine = new SyncEngine(Api, Paths, StateStore, Cache, Log, ProductName);
        Autostart = new AutostartService(Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule!.FileName, AppIdentity.Id);
    }

    public AppPaths Paths { get; }
    public FileLog Log { get; }
    public SettingsStore SettingsStore { get; }
    public Settings Settings { get; }
    public string Version { get; }
    public string UserAgent { get; }
    public AuthService Auth { get; }
    public FileResponseCache Cache { get; }
    public StateStore StateStore { get; }
    public GitHubApi Api { get; }
    public SyncEngine Engine { get; }
    public AutostartService Autostart { get; }

    public string ReleaseRoot => Paths.ResolveReleaseRoot(Settings);

    public void SaveSettings()
    {
        SettingsStore.Save(Settings);
        try
        {
            Autostart.Apply(Settings.Autostart);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Error("Autostart konnte nicht geändert werden.", exception);
        }
    }

    public static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    public static void OpenUrl(Uri uri)
    {
        if (uri.Scheme == Uri.UriSchemeHttps) Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    public void Dispose() => _http.Dispose();
}
