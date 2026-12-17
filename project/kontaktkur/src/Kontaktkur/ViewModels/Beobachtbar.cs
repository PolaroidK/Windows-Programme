using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Kontaktkur.ViewModels;

/// <summary>Grundlage für bindbare Ansichtsmodelle.</summary>
public abstract class Beobachtbar : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Setzen<T>(ref T feld, T wert, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(feld, wert)) return false;
        feld = wert;
        Melden(name);
        return true;
    }

    protected void Melden([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Befehl mit optionaler Freigabebedingung; <see cref="Pruefen"/> aktualisiert die Freigabe.</summary>
public sealed class Befehl(Action<object?> ausfuehren, Func<bool>? erlaubt = null) : ICommand
{
    public Befehl(Action ausfuehren, Func<bool>? erlaubt = null) : this(_ => ausfuehren(), erlaubt)
    {
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => erlaubt?.Invoke() ?? true;

    public void Execute(object? parameter) => ausfuehren(parameter);

    public void Pruefen() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
