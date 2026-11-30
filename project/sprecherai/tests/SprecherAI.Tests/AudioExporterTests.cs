using SprecherAI.Infrastructure;

namespace SprecherAI.Tests;

public sealed class AudioExporterTests
{
    [Fact]
    public async Task ExportWav_CopiesSyntheticAudio()
    {
        var folder = Path.Combine(Path.GetTempPath(), "SprecherAI Tests Ä", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var source = Path.Combine(folder, "synthetic.wav");
        var destination = Path.Combine(folder, "exports", "copy.wav");
        var bytes = Enumerable.Range(0, 256).Select(index => (byte)(255 - index)).ToArray();
        await File.WriteAllBytesAsync(source, bytes);

        try
        {
            var exporter = new WindowsAudioExporter();
            await exporter.ExportWavAsync(source, destination, CancellationToken.None);

            Assert.Equal(bytes, await File.ReadAllBytesAsync(destination));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Export_RespectsCancellationBeforeTouchingDestination()
    {
        var folder = Path.Combine(Path.GetTempPath(), "SprecherAI-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var source = Path.Combine(folder, "synthetic.mp3");
        var destination = Path.Combine(folder, "exports", "copy.mp3");
        await File.WriteAllBytesAsync(source, new byte[256]);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        try
        {
            var exporter = new WindowsAudioExporter();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => exporter.ExportMp3Async(source, destination, cancellation.Token));
            Assert.False(File.Exists(destination));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
