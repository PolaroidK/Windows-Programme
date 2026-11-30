namespace AblageLotse.Core;

public static class GitStatusText
{
    public static string PendingChanges(int count) => count == 1 ? "1 Änderung noch sichern" : $"{count} Änderungen noch sichern";
    public static string Local(GitState state) => string.Join("\n", new[]
    {
        state.LocalChanges > 0 ? PendingChanges(state.LocalChanges) : state.Ahead == 0 ? "Keine ungesicherten Änderungen" : "",
        state.Ahead > 0 ? "Sicherung noch hochladen" : ""
    }.Where(s => s.Length > 0));
    public static string Remote(GitState state) => !state.HasUpstream ? "Noch nicht verbunden" : state.Behind > 0 ? "Neue Änderungen vorhanden" : "Keine neuen Änderungen bekannt";
}
