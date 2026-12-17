using System.Reflection;

namespace Kontaktkur;

/// <summary>Produktversion aus Directory.Build.props, wie sie im Fenstertitel und im hallo erscheint.</summary>
public static class Programmversion
{
    public static string Text { get; } =
        typeof(Programmversion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
}
