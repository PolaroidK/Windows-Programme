using SprecherAI.Infrastructure;

namespace SprecherAI.Tests;

public sealed class AudioExporterTests
{
    [Fact(DisplayName = "Der WAV-Export kopiert die Aufnahme unverändert in einen Ordner mit Umlauten")]
    [Trait("Category", "Funktion:audio")]
    public async Task ExportWav_CopiesSyntheticAudio()
    {
        var folder = TestOrdner.Neu("SprecherAI Tests Ä");
        Directory.CreateDirectory(folder);
        var source = Path.Combine(folder, "synthetic.wav");
        var destination = Path.Combine(folder, "exports", "copy.wav");
        var bytes = Enumerable.Range(0, 256).Select(index => (byte)(255 - index)).ToArray();
        await File.WriteAllBytesAsync(source, bytes);

        try
        {
            await new WindowsAudioExporter().ExportWavAsync(source, destination, CancellationToken.None);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(destination));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
