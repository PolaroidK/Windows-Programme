using System.Text.Json;

namespace AblageLotse.Core;

public enum CredentialChoice { Cancel, KeepMine, TakeGitHub }

/// <summary>Lokale und neuere GitHub-Fassung der Zugänge unterscheiden sich in diesen Dateien (relativ zu Zugänge/).</summary>
/// <param name="FirstOnDevice">Auf diesem Gerät wurde noch nie abgeglichen; welche Fassung neuer ist, lässt sich nicht feststellen.</param>
public sealed record CredentialConflict(IReadOnlyList<string> Paths, bool FirstOnDevice);

/// <summary>Rückfragen des geschützten Bereichs. Das Passwort hält die Oberfläche nur für die laufende Sitzung im Speicher.</summary>
public interface ICredentialPrompts
{
    /// <summary>Passwort der Sitzung; beim ersten Aufruf abgefragt. <c>null</c> bedeutet: ohne Zugänge weiter.</summary>
    Task<char[]?> PassphraseAsync(bool newArchive);
    /// <summary>Verwirft ein abgelehntes Passwort, damit beim nächsten Abgleich erneut gefragt wird.</summary>
    void ForgetPassphrase();
    Task<CredentialChoice> ConflictAsync(CredentialConflict conflict);
}

internal enum CredentialStep { None, Skipped, Record, Seal, Open }
internal sealed record CredentialPlan(CredentialStep Step, string? Note = null, char[]? Passphrase = null, string? Target = null, CredentialFiles? Theirs = null, bool RetireLocal = false);

/// <summary>
/// Geschützter Bereich Zugänge/: Klartext bleibt lokal, versioniert wird nur Zugänge/Zugangsdaten.tar.gpg.
/// Vor dem Laden wird geprüft, ob lokale Änderungen und ein neueres Archiv kollidieren; nach dem Laden wird verschlüsselt oder entpackt.
/// Der zuletzt abgeglichene Archivstand (Git-Blob, kein Geheimnis) liegt im lokalen Benutzerprofil.
/// </summary>
/// <param name="retire">Nimmt eine ersetzte lokale Datei auf, in der Anwendung der Windows-Papierkorb.</param>
public sealed class CredentialVault(string root, string statePath, ICredentialPrompts prompts, Func<string, Task> retire, GpgTool? gpg = null)
{
    private const string Commit = "Zugänge verschlüsselt sichern";

    internal async Task<CredentialPlan> PrepareAsync(GitService git, CancellationToken cancellation)
    {
        var head = await git.BlobAsync("HEAD", CredentialArchive.ArchivePath, cancellation);
        var upstream = await git.BlobAsync("@{upstream}", CredentialArchive.ArchivePath, cancellation);
        if (head == null && upstream == null && !Directory.Exists(CredentialArchive.FolderPath(root))) return new(CredentialStep.None);
        var local = CredentialArchive.ReadLocal(root);
        bool newArchive = head == null && upstream == null;
        if (newArchive && local.IsEmpty) return new(CredentialStep.None);
        var tool = gpg ?? GpgTool.Find();
        if (tool == null) return new(CredentialStep.Skipped, GpgTool.Missing);
        var passphrase = await prompts.PassphraseAsync(newArchive);
        if (passphrase == null) return new(CredentialStep.Skipped, "Zugänge ohne Passwort nicht abgeglichen.");
        try
        {
            var recorded = LoadState();
            var baseBlob = newArchive ? null : recorded ?? head;
            var target = upstream ?? head;
            var basePlain = baseBlob == null ? CredentialFiles.Empty : await OpenBlobAsync(git, tool, baseBlob, passphrase, cancellation);
            var theirs = target == null ? CredentialFiles.Empty : target == baseBlob ? basePlain : await OpenBlobAsync(git, tool, target, passphrase, cancellation);
            // Ein leerer Ordner gilt als noch nicht entpackt, nie als Löschung aller Zugänge.
            bool localChanged = !local.IsEmpty && !local.SameAs(basePlain);
            bool remoteChanged = target != baseBlob;
            // Ohne gemerkten Stand ist bei abweichendem Klartext nicht feststellbar, welche Fassung neuer ist; dann entscheidet der Nutzer.
            if (localChanged && !local.SameAs(theirs) && (remoteChanged || recorded == null && !newArchive))
            {
                var choice = await prompts.ConflictAsync(new(local.Differences(theirs), recorded == null));
                return choice switch
                {
                    CredentialChoice.KeepMine => new(CredentialStep.Seal, Passphrase: passphrase),
                    CredentialChoice.TakeGitHub => new(CredentialStep.Open, Passphrase: passphrase, Target: target, Theirs: theirs, RetireLocal: true),
                    _ => throw new InvalidOperationException("Nicht abgeglichen: Die Zugänge bleiben unverändert erhalten."),
                };
            }
            if (localChanged && !local.SameAs(theirs)) return new(CredentialStep.Seal, Passphrase: passphrase);
            if (!local.SameAs(theirs)) return new(CredentialStep.Open, Passphrase: passphrase, Target: target, Theirs: theirs);
            return new(CredentialStep.Record);
        }
        catch (CredentialPasswordException) { prompts.ForgetPassphrase(); throw; }
    }

    /// <summary>Nach dem Laden: verschlüsseln und lokal sichern oder das Archiv nach Zugänge/ entpacken.</summary>
    internal async Task<string?> FinishAsync(GitService git, CredentialPlan plan, CancellationToken cancellation)
    {
        var tool = gpg ?? GpgTool.Find();
        switch (plan.Step)
        {
            case CredentialStep.Seal when tool != null:
                var content = CredentialArchive.ReadLocal(root);
                if (content.IsEmpty) return null;
                var encrypted = await tool.EncryptAsync(CredentialArchive.Pack(content), plan.Passphrase!, cancellation);
                // Rückprüfung vor dem Ersetzen: Das neue Archiv muss sich mit demselben Passwort zum gleichen Inhalt öffnen lassen.
                if (!CredentialArchive.Unpack(await tool.DecryptAsync(encrypted, plan.Passphrase!, cancellation)).SameAs(content))
                    throw new IOException("Die Zugänge konnten nicht sicher verschlüsselt werden. Es wurde nichts verändert.");
                var path = CredentialArchive.ArchiveFullPath(root);
                var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".ablagelotse-{Guid.NewGuid():N}.partial");
                try { await File.WriteAllBytesAsync(temporary, encrypted, CancellationToken.None); File.Move(temporary, path, true); }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
                await git.CommitCredentialArchiveAsync(Commit, CancellationToken.None);
                SaveState(await git.BlobAsync("HEAD", CredentialArchive.ArchivePath, CancellationToken.None));
                return "Zugänge verschlüsselt gesichert.";
            case CredentialStep.Open when tool != null:
                var head = await git.BlobAsync("HEAD", CredentialArchive.ArchivePath, CancellationToken.None);
                if (head == null) return null;
                var theirs = head == plan.Target && plan.Theirs != null ? plan.Theirs : await OpenBlobAsync(git, tool, head, plan.Passphrase!, CancellationToken.None);
                await CredentialArchive.WriteLocalAsync(root, theirs, plan.RetireLocal ? retire : null, CancellationToken.None);
                SaveState(head);
                return plan.RetireLocal ? "Zugänge aktualisiert; deine abweichende Fassung liegt im Papierkorb." : "Zugänge aktualisiert.";
            case CredentialStep.Record:
                SaveState(await git.BlobAsync("HEAD", CredentialArchive.ArchivePath, CancellationToken.None));
                return null;
            default:
                return plan.Note;
        }
    }

    private static async Task<CredentialFiles> OpenBlobAsync(GitService git, GpgTool tool, string blob, char[] passphrase, CancellationToken cancellation) =>
        CredentialArchive.Unpack(await tool.DecryptAsync(await git.ReadBlobAsync(blob, cancellation), passphrase, cancellation));

    private sealed record State(string Archive);

    private string? LoadState()
    {
        try { return File.Exists(statePath) ? JsonSerializer.Deserialize<State>(File.ReadAllText(statePath))?.Archive : null; }
        catch (JsonException) { return null; }
    }

    private void SaveState(string? blob)
    {
        if (blob == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(statePath)!);
        AtomicFiles.WriteText(statePath, JsonSerializer.Serialize(new State(blob)));
    }
}
