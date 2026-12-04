using Brieftaube.Core.Auth;
using Brieftaube.Core.Platform;
using Brieftaube.Core.Storage;
using Xunit;

namespace Brieftaube.Tests;

/// <summary>Bausteine ohne Netz: Protokoll ohne Geheimnisse, Einstellungen, Autostart, Anmeldedaten.</summary>
public sealed class GrundlagenTests
{
    [Theory]
    [Trait("Category", "Grundlagen")]
    [InlineData("Token gh" + "p_abcdefghijklmnopqrstuvwxyz0123456789 abgelehnt")]
    [InlineData("github" + "_pat_11ABCDEFG0123456789_abcdefghijklmnopqrstuvwxyz")]
    [InlineData("Authorization: Bearer gh" + "u_abcdefghijklmnopqrstuvwxyz0123")]
    public void ProtokollMachtZugangsdatenUnkenntlich(string message)
    {
        var redacted = FileLog.Redact(message);
        Assert.DoesNotContain("abcdefghijklmnopqrstuvwxyz", redacted, StringComparison.Ordinal);
        Assert.Contains("***", redacted, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Grundlagen")]
    public void ProtokolldateiEnthaeltKeinToken()
    {
        var directory = Harness.NewDirectory();
        var path = Path.Combine(directory, "protokoll.log");
        new FileLog(path).Error("Fehler mit gh" + "p_abcdefghijklmnopqrstuvwxyz0123456789", new InvalidOperationException("Bearer gh" + "o_abcdefghijklmnopqrstuvwxyz0123"));
        var text = File.ReadAllText(path);
        Assert.DoesNotContain("ghp_abc", text, StringComparison.Ordinal);
        Assert.DoesNotContain("gho_abc", text, StringComparison.Ordinal);
        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    [Trait("Category", "Grundlagen")]
    public void EinstellungenHabenVorgabenUndBleibenBeiBeschaedigungErhalten()
    {
        var directory = Harness.NewDirectory();
        var store = new SettingsStore(Path.Combine(directory, "einstellungen.json"));
        var defaults = store.Load();
        Assert.False(defaults.SetupCompleted);
        Assert.True(defaults.Autostart);
        Assert.Equal(TimeSpan.FromMinutes(30), defaults.Interval);
        Assert.Empty(defaults.AutoApproveProducts);

        defaults.IntervalMinutes = 1;
        defaults.ExcludedRepositories.Add("k/r");
        store.Save(defaults);
        var loaded = store.Load();
        Assert.Equal(Settings.MinimumIntervalMinutes, loaded.IntervalMinutes);
        Assert.False(loaded.IsIncluded("K/R"));

        File.WriteAllText(Path.Combine(directory, "einstellungen.json"), "{ kaputt");
        Assert.Throws<SettingsCorruptException>(store.Load);
        Assert.Equal("{ kaputt", File.ReadAllText(Path.Combine(directory, "einstellungen.json")));
        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    [Trait("Category", "Grundlagen")]
    public void AblageVorgabeIstDokumenteReleasesUndAenderbar()
    {
        var paths = AppPaths.ForCurrentUser();
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Releases"), paths.DefaultReleaseRoot);
        Assert.Equal(paths.DefaultReleaseRoot, paths.ResolveReleaseRoot(new Settings()));
        Assert.Equal(@"D:\Ablage", paths.ResolveReleaseRoot(new Settings { ReleaseRoot = @"D:\Ablage" }));
        Assert.EndsWith("de.solvex.brieftaube", paths.DataDirectory, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Grundlagen")]
    public void AutostartSchaltetDenRunEintragDesBenutzers()
    {
        var key = @"Software\Brieftaube.Tests\" + Guid.NewGuid().ToString("N");
        var service = new AutostartService(@"C:\Programme\Brieftaube\Brieftaube.exe", "Brieftaube", key);
        try
        {
            Assert.False(service.IsEnabled);
            service.Apply(true);
            Assert.True(service.IsEnabled);
            Assert.Equal(@"""C:\Programme\Brieftaube\Brieftaube.exe"" --autostart", service.Command);
            service.Apply(false);
            Assert.False(service.IsEnabled);
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Brieftaube.Tests", throwOnMissingSubKey: false);
        }
    }

    [Fact]
    [Trait("Category", "Grundlagen")]
    public void PersoenlichesTokenWirdGeprueftUndAbmeldenLoescht()
    {
        var store = new MemoryTokenStore();
        var auth = new AuthService(store, NullLog.Instance);
        var signedOut = false;
        auth.SignedOut += (_, _) => signedOut = true;
        Assert.Throws<ArgumentException>(() => auth.SavePersonalToken("zu kurz"));
        auth.SavePersonalToken("  github_pat_testwert_ohne_bedeutung_0001  ");
        Assert.Equal("github_pat_testwert_ohne_bedeutung_0001", store.Read()!.AccessToken);
        Assert.True(auth.IsSignedIn);
        auth.SignOut();
        Assert.False(auth.IsSignedIn);
        Assert.True(signedOut);
    }
}
