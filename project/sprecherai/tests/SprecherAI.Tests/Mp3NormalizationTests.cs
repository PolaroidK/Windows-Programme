using System.Diagnostics;
using System.Text.Json;
using NAudio.Wave;
using SprecherAI.Infrastructure;

namespace SprecherAI.Tests;

public sealed class Mp3NormalizationTests : IDisposable
{
    private readonly string folder = TestOrdner.Neu("SprecherAI MP3 Ä");

    public Mp3NormalizationTests() => Directory.CreateDirectory(folder);

    [Theory(DisplayName = "Der MP3-Export gleicht auf 89 dB an, ohne das Original zu verändern")]
    [Trait("Category", "Funktion:audio")]
    [InlineData(0.005, 1)]
    [InlineData(0.4, 2)]
    public async Task Mp3Export_AdjustsAudioTo89Db_WithoutChangingOriginal(double amplitude, int channels)
    {
        var source = CreateMp3(amplitude, channels);
        var original = await File.ReadAllBytesAsync(source);
        var destination = Path.Combine(folder, "Ausgabe mit Umlauten äöü.mp3");
        var before = await AnalyzeAsync(source);
        await new WindowsAudioExporter().ExportMp3Async(source, destination, CancellationToken.None);
        var after = await AnalyzeAsync(destination);

        Assert.InRange(after.GetProperty("loudness_db").GetDouble(), 88.24, 89.76);
        Assert.InRange(after.GetProperty("peak").GetDouble(), 0, 1);
        Assert.True(Math.Abs(before.GetProperty("loudness_db").GetDouble() - after.GetProperty("loudness_db").GetDouble()) > 1);
        Assert.Equal(original, await File.ReadAllBytesAsync(source));
        using var sourceReader = new Mp3FileReader(source);
        using var destinationReader = new Mp3FileReader(destination);
        using var sourcePcm = new MemoryStream();
        using var destinationPcm = new MemoryStream();
        sourceReader.CopyTo(sourcePcm);
        destinationReader.CopyTo(destinationPcm);
        Assert.Equal(sourcePcm.Length, destinationPcm.Length);
        Assert.Equal(sourceReader.WaveFormat.Channels, destinationReader.WaveFormat.Channels);
        Assert.Empty(Directory.GetDirectories(folder));

        var repeated = Path.Combine(folder, "erneut.mp3");
        await new WindowsAudioExporter().ExportMp3Async(destination, repeated, CancellationToken.None);
        var repeatedAnalysis = await AnalyzeAsync(repeated);
        Assert.Equal(after.GetProperty("loudness_db").GetDouble(), repeatedAnalysis.GetProperty("loudness_db").GetDouble(), 2);
    }

    [Fact(DisplayName = "Der MP3-Export begrenzt die Verstärkung, wenn 89 dB übersteuern würden")]
    [Trait("Category", "Funktion:audio")]
    public async Task Mp3Export_LimitsGainWhen89DbWouldClip()
    {
        var source = CreateMp3(0.0005, 1, addPeak: true);
        var destination = Path.Combine(folder, "begrenzt.mp3");
        await new WindowsAudioExporter().ExportMp3Async(source, destination, CancellationToken.None);
        var analysis = await AnalyzeAsync(destination);
        Assert.InRange(analysis.GetProperty("peak").GetDouble(), 0.1, 1);
        Assert.True(analysis.GetProperty("loudness_db").GetDouble() < 88.24);
    }

    [Fact(DisplayName = "Der Export von WAV nach MP3 gleicht ebenfalls an")]
    [Trait("Category", "Funktion:audio")]
    public async Task WavToMp3Export_AlsoNormalizes()
    {
        var source = CreateWav(0.01, 1, false);
        var destination = Path.Combine(folder, "normalisiert.mp3");
        await new WindowsAudioExporter().ExportMp3Async(source, destination, CancellationToken.None);
        var analysis = await AnalyzeAsync(destination);
        Assert.InRange(analysis.GetProperty("loudness_db").GetDouble(), 88.24, 89.76);
    }

    [Fact(DisplayName = "Eine ungültige MP3 erhält das vorhandene Ziel und räumt Zwischendateien weg")]
    [Trait("Category", "Funktion:audio")]
    public async Task InvalidMp3_PreservesExistingDestinationAndCleansTemporaryFiles()
    {
        var source = Path.Combine(folder, "ungültig.mp3");
        var destination = Path.Combine(folder, "vorhanden.mp3");
        await File.WriteAllTextAsync(source, "synthetische ungültige MP3");
        byte[] original = [1, 2, 3, 4];
        await File.WriteAllBytesAsync(destination, original);
        await Assert.ThrowsAsync<InvalidDataException>(() => new WindowsAudioExporter().ExportMp3Async(source, destination, CancellationToken.None));
        Assert.Equal(original, await File.ReadAllBytesAsync(destination));
        Assert.Empty(Directory.GetDirectories(folder));
    }

    [Fact(DisplayName = "Ein Abbruch während des Exports erhält das Ziel und räumt Zwischendateien weg")]
    [Trait("Category", "Funktion:audio")]
    public async Task CancellationDuringExport_PreservesDestinationAndCleansTemporaryFiles()
    {
        var source = Path.Combine(folder, "große-synthetische-datei.mp3");
        var destination = Path.Combine(folder, "vorhanden.mp3");
        using (var input = File.Create(source)) input.SetLength(128 * 1024 * 1024);
        byte[] original = [1, 2, 3, 4];
        await File.WriteAllBytesAsync(destination, original);
        using var cancellation = new CancellationTokenSource();
        var export = new WindowsAudioExporter().ExportMp3Async(source, destination, cancellation.Token);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!Directory.EnumerateDirectories(folder).Any() && !export.IsCompleted)
            await Task.Delay(1, deadline.Token);
        Assert.False(export.IsCompleted);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => export);
        Assert.Equal(original, await File.ReadAllBytesAsync(destination));
        Assert.Empty(Directory.GetDirectories(folder));
    }

    [Fact(DisplayName = "Ein Export auf die Quelldatei selbst wird abgelehnt und erhält das Original")]
    [Trait("Category", "Funktion:audio")]
    public async Task SamePath_PreservesOriginal()
    {
        var source = CreateMp3(0.01, 1);
        var original = await File.ReadAllBytesAsync(source);
        await Assert.ThrowsAsync<IOException>(() => new WindowsAudioExporter().ExportMp3Async(source, source, CancellationToken.None));
        Assert.Equal(original, await File.ReadAllBytesAsync(source));
    }

    [Fact(DisplayName = "Ein gesperrtes Ziel bleibt unverändert und Zwischendateien werden entfernt")]
    [Trait("Category", "Funktion:audio")]
    public async Task LockedDestination_PreservesOriginalAndCleansTemporaryFiles()
    {
        var source = CreateMp3(0.01, 1);
        var destination = Path.Combine(folder, "gesperrt.mp3");
        byte[] original = [1, 2, 3, 4];
        await File.WriteAllBytesAsync(destination, original);
        using (var locked = new FileStream(destination, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new WindowsAudioExporter().ExportMp3Async(source, destination, CancellationToken.None));
        Assert.Equal(original, await File.ReadAllBytesAsync(destination));
        Assert.Empty(Directory.GetDirectories(folder));
    }

    private string CreateMp3(double amplitude, int channels, bool addPeak = false)
    {
        var wav = CreateWav(amplitude, channels, addPeak);
        var mp3 = Path.Combine(folder, "original.mp3");
        using var reader = new WaveFileReader(wav);
        MediaFoundationEncoder.EncodeToMp3(reader, mp3);
        return mp3;
    }

    private string CreateWav(double amplitude, int channels, bool addPeak)
    {
        var path = Path.Combine(folder, "synthetisch.wav");
        using var writer = new WaveFileWriter(path, new WaveFormat(44100, 16, channels));
        for (var index = 0; index < 44100 * 4; index++)
        {
            var sample = amplitude * (0.6 * Math.Sin(2 * Math.PI * 440 * index / 44100) + 0.4 * Math.Sin(2 * Math.PI * 1000 * index / 44100));
            if (addPeak && index is >= 88200 and < 88400) sample = 0.95 * Math.Sin(2 * Math.PI * 1000 * index / 44100);
            for (var channel = 0; channel < channels; channel++) writer.WriteSample((float)sample);
        }
        return path;
    }

    private static async Task<JsonElement> AnalyzeAsync(string path)
    {
        var startInfo = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "tools", "mp3rgain.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var argument in new[] { "-n", "-r", "-o", "json", path }) startInfo.ArgumentList.Add(argument);
        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { if (!process.HasExited) process.Kill(entireProcessTree: true); throw; }
        Assert.True(process.ExitCode == 0, await error);
        using var json = JsonDocument.Parse(await output);
        return json.RootElement.GetProperty("files")[0].Clone();
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);
}
