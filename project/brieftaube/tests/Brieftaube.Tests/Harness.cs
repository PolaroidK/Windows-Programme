using System.Text;
using Brieftaube.Core.Auth;
using Brieftaube.Core.GitHub;
using Brieftaube.Core.Storage;
using Brieftaube.Core.Sync;

namespace Brieftaube.Tests;

/// <summary>
/// Vollständiger Kern gegen die simulierte API. Programmdaten und Ablage liegen unter der Build-Ausgabe
/// (build/brieftaube/…/test-daten), nie in der echten Ablage.
/// </summary>
internal sealed class Harness : IDisposable
{
    public Harness(FakeGitHub? server = null)
    {
        Server = server ?? new FakeGitHub();
        Root = NewDirectory();
        Paths = new AppPaths(Path.Combine(Root, "daten"), Path.Combine(Root, "Releases"));
        Tokens = new MemoryTokenStore(new StoredCredential(StoredCredential.PersonalToken, Server.ValidToken));
        Restart();
    }

    public FakeGitHub Server { get; }
    public string Root { get; }
    public AppPaths Paths { get; }
    public MemoryTokenStore Tokens { get; }
    public Settings Settings { get; set; } = new() { SetupCompleted = true };
    public SyncEngine Engine { get; private set; } = null!;
    public GitHubApi Api { get; private set; } = null!;
    public string ReleaseRoot => Paths.ResolveReleaseRoot(Settings);

    public static string NewDirectory()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "test-daten", Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>Neue Instanzen auf denselben Ordnern, wie nach einem Neustart des Programms.</summary>
    public void Restart()
    {
        var log = NullLog.Instance;
        var cache = new FileResponseCache(Paths.CacheFile, log);
        Api = new GitHubApi(new HttpClient(Server), new AuthService(Tokens, log), cache, log, "Brieftaube-Test/1.0", FakeGitHub.ApiBase);
        Engine = new SyncEngine(Api, Paths, new StateStore(Paths.StateFile, log), cache, log, "Brieftaube");
    }

    public Task<SyncReport> RunAsync() => Engine.RunAsync(Settings, CancellationToken.None);

    public string InRoot(params string[] parts) => Path.Combine([ReleaseRoot, .. parts]);

    public static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Aufräumen ist bestmöglich; Reste liegen nur unter build/.
        }
    }
}
