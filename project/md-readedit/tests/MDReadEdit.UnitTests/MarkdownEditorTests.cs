using System.Runtime.ExceptionServices;
using System.Windows;
using ICSharpCode.AvalonEdit;
using Xunit;

namespace MDReadEdit.UnitTests;

public sealed class MarkdownEditorTests
{
    // Ausgangslage (Zeile mit Cursor am Ende) → Text nach Eingabe.
    public static TheoryData<string, string> Fortsetzungen => new()
    {
        { "- Punkt", "- Punkt" + Environment.NewLine + "- " },
        { "- [x] Fertig", "- [x] Fertig" + Environment.NewLine + "- [ ] " },
        { "9. Punkt", "9. Punkt" + Environment.NewLine + "10. " },
        { "> Zitat", "> Zitat" + Environment.NewLine + "> " },
        { "- ", "" }
    };

    [Theory(DisplayName = "Eingabe setzt Listen und Zitate fort; ein leerer Eintrag beendet die Liste")]
    [MemberData(nameof(Fortsetzungen))]
    [Trait("Category", "Funktion:editor")]
    public void EingabeSetztBlockFort(string zeile, string erwartet)
    {
        var ergebnis = AufStaThread(() =>
        {
            var editor = new TextEditor { Text = zeile };
            editor.CaretOffset = zeile.Length;
            Assert.True(new MarkdownEditorCommands(editor, new Window(), () => false).ContinueBlock());
            return editor.Text;
        });
        Assert.Equal(erwartet, ergebnis);
    }

    // WPF-Steuerelemente verlangen einen STA-Thread.
    private static T AufStaThread<T>(Func<T> aktion)
    {
        T ergebnis = default!;
        ExceptionDispatchInfo? fehler = null;
        var thread = new Thread(() =>
        {
            try { ergebnis = aktion(); }
            catch (Exception ex) { fehler = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        fehler?.Throw();
        return ergebnis;
    }
}
