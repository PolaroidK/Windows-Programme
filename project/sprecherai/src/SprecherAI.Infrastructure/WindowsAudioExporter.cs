using NAudio.Wave;
using OneAudio;
using SprecherAI.Application;

namespace SprecherAI.Infrastructure;

public sealed class WindowsAudioExporter : IAudioExporter
{
    public async Task ExportWavAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureDestinationDirectory(destinationPath);
        if (Path.GetExtension(sourcePath).Equals(".wav", StringComparison.OrdinalIgnoreCase))
        {
            await CopyAsync(sourcePath, destinationPath, cancellationToken);
            return;
        }
        using var reader = new Mp3FileReader(sourcePath);
        WaveFileWriter.CreateWaveFile(destinationPath, reader);
    }

    public Task ExportMp3Async(string sourcePath, string destinationPath, CancellationToken cancellationToken) =>
        Task.Run(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = Path.GetFullPath(sourcePath);
            var destination = Path.GetFullPath(destinationPath);
            if (source.Equals(destination, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Originalaufnahme und MP3-Export müssen unterschiedliche Dateien sein.");
            EnsureDestinationDirectory(destination);
            var workDirectory = Path.Combine(Path.GetDirectoryName(destination)!, ".sprecherai-export-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDirectory);
            var temporaryFile = Path.Combine(workDirectory, "audio.mp3");
            try
            {
                if (Path.GetExtension(source).Equals(".mp3", StringComparison.OrdinalIgnoreCase))
                    await CopyAsync(source, temporaryFile, cancellationToken);
                else
                    await ExportAsync(source, temporaryFile, cancellationToken, (input, output) => MediaFoundationEncoder.EncodeToMp3(input, output));
                await WindowsMp3Normalizer.NormalizeAsync(temporaryFile, cancellationToken);
                using (var reader = new Mp3FileReader(temporaryFile))
                    if (reader.Length == 0) throw new InvalidDataException("Der MP3-Export enthält kein Audio.");
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(temporaryFile, destination, overwrite: true);
            }
            finally { Directory.Delete(workDirectory, recursive: true); }
        }, cancellationToken);

    public async Task ExportFlacAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureDestinationDirectory(destinationPath);
        await Task.Run(() => Audio.Transcode(sourcePath, destinationPath, cancellationToken: cancellationToken), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static Task ExportAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken, Action<IWaveProvider, string> encode)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureDestinationDirectory(destinationPath);
        using var reader = new WaveFileReader(sourcePath);
        encode(new CancellationWaveProvider(reader, cancellationToken), destinationPath);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    private static async Task CopyAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureDestinationDirectory(destinationPath);
        await using var source = File.OpenRead(sourcePath);
        await using var destination = File.Create(destinationPath);
        await source.CopyToAsync(destination, cancellationToken);
    }

    private static void EnsureDestinationDirectory(string destinationPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(destinationPath));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
    }

    private sealed class CancellationWaveProvider(IWaveProvider source, CancellationToken token) : IWaveProvider
    {
        public WaveFormat WaveFormat => source.WaveFormat;
        public int Read(Span<byte> buffer) { token.ThrowIfCancellationRequested(); return source.Read(buffer); }
    }
}
