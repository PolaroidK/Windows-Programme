using System.IO;
using Microsoft.VisualBasic.FileIO;

namespace UpdateChecker.Tests;

public static class WorkingFiles
{
    public static void Recycle(string path, string? boundary = null)
    {
        string root = Path.GetFullPath(boundary ?? Path.GetTempPath());
        if (Path.Exists(root) && File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Ein verknüpfter Arbeitsbereich wird nicht bereinigt.");
        string target = Path.GetFullPath(path);
        string relative = Path.GetRelativePath(root, target);
        if (relative == "." || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative))
            throw new IOException("Die Arbeitsdatei liegt außerhalb des freigegebenen Bereichs.");
        string current = root;
        foreach (string part in relative.Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, part);
            if (Path.Exists(current) && File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Verknüpfte Arbeitsdateien werden nicht bereinigt.");
        }
        if (!Path.Exists(target)) return;
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" && Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted")
        {
            if (Directory.Exists(target)) Directory.Delete(target, true); else File.Delete(target);
            return;
        }
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Für lokale Arbeitsdateien ist der Windows-Papierkorb erforderlich.");
        if (Directory.Exists(target)) FileSystem.DeleteDirectory(target, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
        else FileSystem.DeleteFile(target, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
        if (Path.Exists(target)) throw new IOException("Die Arbeitsdatei wurde nicht in den Papierkorb verschoben.");
    }
}
