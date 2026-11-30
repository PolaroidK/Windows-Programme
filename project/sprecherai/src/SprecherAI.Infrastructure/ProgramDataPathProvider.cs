using SprecherAI.Application;

namespace SprecherAI.Infrastructure;

public sealed class ProgramDataPathProvider : IPathProvider
{
    public ProgramDataPathProvider(string? root = null) => Root = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SprecherAI");

    public string Root { get; }

    public string Projects => Path.Combine(Root, "projects");

    public string Logs => Path.Combine(Root, "logs");

    public string Output => Path.Combine(Root, "output");

    public void EnsureDirectories()
    {
        foreach (var path in new[] { Root, Projects, Logs, Output }) Directory.CreateDirectory(path);
    }
}
