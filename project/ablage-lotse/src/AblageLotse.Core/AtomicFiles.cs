using System.Text;

namespace AblageLotse.Core;

public static class AtomicFiles
{
    public static void WriteText(string path, string text)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".ablagelotse-{Guid.NewGuid():N}.partial");
        try
        {
            File.WriteAllText(temporary, text, new UTF8Encoding(false));
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
