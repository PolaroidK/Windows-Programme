using SprecherAI.Application;

namespace SprecherAI.Infrastructure;

public sealed class ProgramDataPathProvider : IPathProvider
{
    /// <summary>Kennung von SprecherAI; benennt den Datenordner unter ProgramData.</summary>
    public const string Identity = "de.solvex.sprecherai";

    /// <summary>Bis Version 1.0 verwendeter Datenordner unter ProgramData.</summary>
    public const string LegacyFolderName = "SprecherAI";

    public ProgramDataPathProvider(string? root = null) => Root = root ?? DefaultRoot(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));

    /// <summary>Datenordner der Kennung; übernimmt beim ersten Start den bisherigen Ordner <c>ProgramData\SprecherAI</c>.</summary>
    public static string DefaultRoot(string commonApplicationData) =>
        LegacyDataMigration.Migrate(Path.Combine(commonApplicationData, LegacyFolderName), Path.Combine(commonApplicationData, Identity));

    public string Root { get; }

    public string Projects => Path.Combine(Root, "projects");

    public string Logs => Path.Combine(Root, "logs");

    public string Output => Path.Combine(Root, "output");

    public void EnsureDirectories()
    {
        foreach (var path in new[] { Root, Projects, Logs, Output }) Directory.CreateDirectory(path);
    }
}
