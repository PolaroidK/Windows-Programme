using System.Text;
using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Fensterloser Dokumentleser als isolierter Prozess.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "leseprozess")]
public sealed class LeseprozessTests
{
    [Fact(DisplayName = "Ein einziger fensterloser Leseprozess bedient viele Dokumente")]
    public async Task EinEinzigerFensterloserLeseprozessBedientVieleDokumente()
    {
        using var reader = new DocumentReaderClient(LeserPfad);
        for (int i = 0; i < 40; i++) Pruefe((await reader.ReadAsync(Source($"Grüße {i}.md", Encoding.UTF8.GetBytes("Inhalt ß " + i)))).Text == "Inhalt ß " + i);
        Pruefe((await reader.ReadAsync(Source("Kaputt.pdf", [1, 2, 3]))).Searchable == false);
        Pruefe((await reader.ReadAsync(Source("Text.rtf", @"{\rtf1\ansi Hallo RTF}"u8.ToArray()))).Text.Contains("Hallo RTF"));
        Pruefe(reader.Starts == 1, $"{reader.Starts} Prozessstarts");
        using var stop = new CancellationTokenSource(); stop.Cancel();
        await Abgelehnt<OperationCanceledException>(() => reader.ReadAsync(Source("Abbruch.md", [65]), stop.Token));
        Pruefe((await reader.ReadAsync(Source("Danach.md", [66]))).Text == "B");
    }

    [Fact(DisplayName = "Absturz des Leseprozesses betrifft nur das aktuelle Dokument")]
    public async Task AbsturzDesLeseprozessesBetrifftNurDasAktuelleDokument()
    {
        var name = Path.GetFileNameWithoutExtension(LeserPfad); var before = System.Diagnostics.Process.GetProcessesByName(name).Select(p => p.Id).ToHashSet();
        using var reader = new DocumentReaderClient(LeserPfad); await reader.ReadAsync(Source("Vorher.md", [65]));
        foreach (var process in System.Diagnostics.Process.GetProcessesByName(name).Where(p => !before.Contains(p.Id))) { process.Kill(); process.WaitForExit(); }
        Pruefe((await reader.ReadAsync(Source("Nachher.md", [67]))).Text == "C" && reader.Starts == 2);
    }

    [Fact(DisplayName = "Untätiger Leseprozess wird beendet")]
    public async Task UntaetigerLeseprozessWirdBeendet()
    {
        var name = Path.GetFileNameWithoutExtension(LeserPfad); var before = System.Diagnostics.Process.GetProcessesByName(name).Select(p => p.Id).ToHashSet();
        using var reader = new DocumentReaderClient(LeserPfad, idle: TimeSpan.FromMilliseconds(100)); await reader.ReadAsync(Source("Kurz.md", [65]));
        await Task.Delay(1500);
        Pruefe(!System.Diagnostics.Process.GetProcessesByName(name).Any(p => !before.Contains(p.Id)));
    }

    [Fact(DisplayName = "Fehlender Leseprozess blockiert nicht")]
    public async Task FehlenderLeseprozessBlockiertNicht()
    {
        using var reader = new DocumentReaderClient(Path.Combine(Wurzel, "fehlt.exe"));
        Pruefe(!(await reader.ReadAsync(Source("x.md", [65]))).Searchable);
    }
}
