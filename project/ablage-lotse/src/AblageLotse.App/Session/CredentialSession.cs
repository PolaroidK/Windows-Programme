using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>
/// Passwort der Zugänge für die laufende Sitzung: einmal abgefragt, nur im Arbeitsspeicher gehalten,
/// nie gespeichert oder protokolliert und beim Schließen der Sitzung überschrieben.
/// </summary>
internal sealed class CredentialSession(IUserPrompts prompts) : ICredentialPrompts, IDisposable
{
    private char[]? passphrase;

    public Task<char[]?> PassphraseAsync(bool newArchive) => Task.FromResult(passphrase ??= prompts.AskPassphrase(newArchive));

    public void ForgetPassphrase()
    {
        if (passphrase != null) Array.Clear(passphrase);
        passphrase = null;
    }

    public Task<CredentialChoice> ConflictAsync(CredentialConflict conflict) => Task.FromResult(prompts.ChooseCredentials(conflict));

    public void Dispose() => ForgetPassphrase();
}
