using NAudio.Wave;
using SprecherAI.Infrastructure;

namespace SprecherAI.Tests;

public sealed class AudioDurationTests
{
    [Fact]
    public async Task Duration_IsReadFromSyntheticWavAndEncodedMp3()
    {
        var directory = Path.Combine(Path.GetTempPath(), "SprecherAI-DurationTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var wav = Path.Combine(directory, "synthetic.wav");
            using (var writer = new WaveFileWriter(wav, new WaveFormat(44100, 16, 1))) writer.Write(new byte[88200]);
            var reader = new WindowsAudioDurationReader();
            Assert.Equal(TimeSpan.FromSeconds(1), await reader.ReadAsync(wav, CancellationToken.None));
            var mp3 = Path.Combine(directory, "synthetic.mp3");
            await new WindowsAudioExporter().ExportMp3Async(wav, mp3, CancellationToken.None);
            var duration = await reader.ReadAsync(mp3, CancellationToken.None);
            Assert.InRange(duration.TotalSeconds, 1, 1.2);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task Duration_CanBeCancelledBeforeOpeningFile()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new WindowsAudioDurationReader().ReadAsync("missing.mp3", cancellation.Token));
    }
}
