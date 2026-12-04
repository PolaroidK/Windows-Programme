using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Fragt das Passwort der Zugänge ab; bei einem neuen Archiv mit Bestätigung.</summary>
internal sealed class PassphraseWindow : Window
{
    private readonly PasswordBox first = new() { Margin = new Thickness(0, 0, 0, 12) };
    private readonly PasswordBox? second;
    private char[]? result;

    private PassphraseWindow(bool newArchive)
    {
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Title = "Zugänge"; Width = 460; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock
        {
            Text = newArchive ? "Passwort für das neue verschlüsselte Archiv der Zugänge festlegen." : "Passwort der Zugänge für diese Sitzung eingeben.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        System.Windows.Automation.AutomationProperties.SetName(first, "Passwort");
        panel.Children.Add(first);
        if (newArchive)
        {
            second = new PasswordBox { Margin = new Thickness(0, 0, 0, 12) };
            System.Windows.Automation.AutomationProperties.SetName(second, "Passwort wiederholen");
            panel.Children.Add(new TextBlock { Text = "Wiederholen", Margin = new Thickness(0, 0, 0, 5) }); panel.Children.Add(second);
        }
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        error.SetResourceReference(ForegroundProperty, "AccentBrush"); panel.Children.Add(error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(new Button { Content = "Ohne Zugänge", IsCancel = true });
        var accept = new Button { Content = "Übernehmen", IsDefault = true };
        accept.SetResourceReference(StyleProperty, "PrimaryButton");
        accept.Click += (_, _) =>
        {
            var chosen = Read(first);
            if (chosen.Length == 0 || chosen.AsSpan().IndexOfAny('\r', '\n') >= 0) { Array.Clear(chosen); error.Text = "Bitte ein Passwort ohne Zeilenumbruch eingeben."; first.Focus(); return; }
            if (second != null)
            {
                var repeated = Read(second); bool same = repeated.AsSpan().SequenceEqual(chosen); Array.Clear(repeated);
                if (!same) { Array.Clear(chosen); error.Text = "Die Passwörter stimmen nicht überein."; second.Focus(); return; }
            }
            result = chosen; first.Clear(); second?.Clear(); DialogResult = true;
        };
        actions.Children.Add(accept); panel.Children.Add(actions); Content = panel;
        Loaded += (_, _) => first.Focus();
        Closed += (_, _) => { first.Clear(); second?.Clear(); };
    }

    public static char[]? Ask(Window owner, bool newArchive)
    {
        var window = new PassphraseWindow(newArchive);
        if (owner.IsVisible) window.Owner = owner;
        return window.ShowDialog() == true ? window.result : null;
    }

    /// <summary>Kopiert das Passwort aus dem geschützten Speicher, ohne eine unveränderliche Zeichenkette anzulegen.</summary>
    private static char[] Read(PasswordBox box)
    {
        using var secure = box.SecurePassword;
        var pointer = Marshal.SecureStringToGlobalAllocUnicode(secure);
        try
        {
            var chars = new char[secure.Length];
            Marshal.Copy(pointer, chars, 0, chars.Length);
            return chars;
        }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(pointer); }
    }
}

/// <summary>Lokal geänderte Zugänge treffen auf eine andere Fassung von GitHub; nichts wird still überschrieben.</summary>
internal sealed class CredentialConflictWindow : Window
{
    private CredentialChoice choice = CredentialChoice.Cancel;

    private CredentialConflictWindow(CredentialConflict conflict)
    {
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Title = "Zugänge abgleichen"; Width = 560; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var names = string.Join("\n", conflict.Paths.Take(8).Select(p => "• " + p)) + (conflict.Paths.Count > 8 ? $"\n• und {conflict.Paths.Count - 8} weitere" : "");
        var intro = conflict.FirstOnDevice
            ? "Die Zugänge auf diesem Gerät weichen vom Archiv auf GitHub ab:"
            : "Die Zugänge wurden hier geändert und auf einem anderen Gerät neu gesichert:";
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock { Text = intro + "\n\n" + names + "\n\nWelche Fassung soll gelten? Ersetzte Dateien dieses Geräts kommen in den Papierkorb; die GitHub-Fassung bleibt im Verlauf erhalten.", TextWrapping = TextWrapping.Wrap, FontSize = 16 });
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
        void Add(string text, CredentialChoice value, bool cancel)
        {
            var button = new Button { Content = text, IsCancel = cancel };
            button.Click += (_, _) => { choice = value; DialogResult = value != CredentialChoice.Cancel; };
            actions.Children.Add(button);
        }
        Add("Abbrechen", CredentialChoice.Cancel, true);
        Add("GitHub-Fassung übernehmen", CredentialChoice.TakeGitHub, false);
        Add("Meine Fassung behalten", CredentialChoice.KeepMine, false);
        panel.Children.Add(actions); Content = panel;
    }

    public static CredentialChoice Ask(Window owner, CredentialConflict conflict)
    {
        var window = new CredentialConflictWindow(conflict);
        if (owner.IsVisible) window.Owner = owner;
        window.ShowDialog();
        return window.choice;
    }
}
