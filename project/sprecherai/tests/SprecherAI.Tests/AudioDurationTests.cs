using NAudio.Wave;
using SprecherAI.Infrastructure;

namespace SprecherAI.Tests;

public sealed class AudioDurationTests
{
    [Fact(DisplayName = "Die Audiodauer wird aus WAV und kodierter MP3 gelesen und lässt sich vor dem Öffnen abbrechen")]
    [Trait("Category", "Funktion:audio")]
    public async Task Duration_IsReadFromWavAndMp3AndHonoursCancellation()
    {
        var directory = TestOrdner.Neu("Audiodauer");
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
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadAsync(Path.Combine(directory, "fehlt.mp3"), cancellation.Token));
        }
        finally { Directory.Delete(directory, true); }
    }
}
