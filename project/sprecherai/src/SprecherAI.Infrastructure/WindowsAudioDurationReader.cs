using NAudio.Wave;
using SprecherAI.Application;

namespace SprecherAI.Infrastructure;

public sealed class WindowsAudioDurationReader : IAudioDurationReader
{
    public Task<TimeSpan> ReadAsync(string filePath, CancellationToken cancellationToken) => Task.Run(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        using WaveStream reader = Path.GetExtension(filePath).Equals(".wav", StringComparison.OrdinalIgnoreCase)
            ? new WaveFileReader(filePath) : new Mp3FileReader(filePath);
        var duration = reader.TotalTime;
        if (duration <= TimeSpan.Zero) throw new InvalidDataException("Die Audiodauer ist nicht verfügbar.");
        cancellationToken.ThrowIfCancellationRequested();
        return duration;
    }, cancellationToken);
}
