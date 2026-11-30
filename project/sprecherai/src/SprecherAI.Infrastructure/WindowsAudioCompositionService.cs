using NAudio.Wave;
using OneAudio;
using SprecherAI.Application;
using System.Collections.Concurrent;

namespace SprecherAI.Infrastructure;

public sealed class WindowsAudioCompositionService(IPathProvider paths, IMediaLibrary library, IAudioExporter exporter) : IAudioCompositionService
{
    private const int Rate = 44100;
    private const int Channels = 2;
    private const int Block = 4096;
    private const int EdgeFrames = 220;
    private static readonly ConcurrentDictionary<string, byte> ActiveDirectories = new(StringComparer.OrdinalIgnoreCase);
    private string CacheRoot => Path.Combine(paths.Root, "cache", "contributions");
    private sealed record Prepared(string Path, long Frames, double Gain);

    public async Task<RenderedContribution> RenderAsync(ContributionProject project, string format, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ContributionValidation.Validate(project);
        if (project.Parts.Count == 0) throw new InvalidDataException("Der Beitrag enthält noch keine Teile.");
        format = format.ToLowerInvariant();
        if (format is not ("mp3" or "wav" or "flac")) throw new ArgumentException("Unbekanntes Ausgabeformat.");
        var entries = (await library.ReadAsync(cancellationToken)).ToDictionary(m => m.Id);
        CleanupStaleRenders();
        var directory = Path.Combine(CacheRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        ActiveDirectories.TryAdd(directory, 0);
        try
        {
            var master = Path.Combine(directory, "master.wav");
            await Task.Run(() =>
            {
                var prepared = new List<Prepared>();
                for (var i = 0; i < project.Parts.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var part = project.Parts[i];
                    if (part.MediaId is not Guid mediaId || !entries.TryGetValue(mediaId, out var media))
                        throw new InvalidDataException($"Für „{part.Name}“ fehlt eine Aufnahme.");
                    var converted = Path.Combine(directory, $"convert-{i}.wav");
                    Audio.Transcode(library.ResolvePath(media), converted, new TranscodeOptions
                    {
                        SampleRate = Rate, Channels = Channels, Wav = new() { SampleType = NativeSampleType.IeeeFloat32 }
                    }, cancellationToken);
                    var trimmed = Path.Combine(directory, $"part-{i}.wav");
                    long frames;
                    using (var reader = Audio.Open(converted, cancellationToken: cancellationToken))
                    using (var writer = new WaveFileWriter(trimmed, WaveFormat.CreateIeeeFloatWaveFormat(Rate, Channels)))
                    {
                        var total = reader.LengthFrames;
                        var start = SecondsToFrames(part.StartSeconds);
                        var end = part.EndSeconds is double endSeconds ? SecondsToFrames(endSeconds) : total;
                        if (start >= end || end > total) throw new InvalidDataException($"Die Schnittgrenzen von „{part.Name}“ liegen außerhalb der Aufnahme.");
                        frames = end - start;
                        reader.Seek(start);
                        var buffer = new float[Block * Channels];
                        long remaining = frames;
                        while (remaining > 0)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var count = reader.Read(buffer.AsSpan(0, (int)Math.Min(Block, remaining) * Channels));
                            if (count == 0) throw new InvalidDataException("Eine Aufnahme endet unerwartet.");
                            writer.WriteSamples(buffer, 0, count * Channels);
                            remaining -= count;
                        }
                    }
                    File.Delete(converted);
                    var measured = Audio.Measure(trimmed, cancellationToken: cancellationToken);
                    var automaticDb = double.IsFinite(measured.IntegratedLufs) ? -18 - measured.IntegratedLufs : 0;
                    var gain = Math.Pow(10, (automaticDb + part.GainDb) / 20);
                    if (!double.IsFinite(gain)) throw new InvalidDataException("Der Audiopegel ist ungültig.");
                    prepared.Add(new(trimmed, frames, gain));
                    progress?.Report(0.5 * (i + 1) / project.Parts.Count);
                }
                var overlaps = new long[prepared.Count];
                for (var i = 0; i < prepared.Count - 1; i++)
                {
                    var part = project.Parts[i];
                    if (part.Transition == AudioTransition.Direct) continue;
                    var length = SecondsToFrames(part.TransitionSeconds);
                    if (length <= 0) throw new InvalidDataException("Pausen und Überblendungen benötigen eine positive Dauer.");
                    if (part.Transition == AudioTransition.Crossfade)
                    {
                        if (length > prepared[i].Frames || length > prepared[i + 1].Frames)
                            throw new InvalidDataException("Eine Überblendung ist länger als einer ihrer Nachbarteile.");
                        overlaps[i] = length;
                    }
                }
                for (var i = 1; i < prepared.Count; i++)
                    if (overlaps[i - 1] + overlaps[i] > prepared[i].Frames)
                        throw new InvalidDataException("Die beiden Überblendungen eines Teils überlagern sich vollständig. Bitte kürzere Übergänge wählen.");
                Mix(project, prepared, overlaps, master, progress, cancellationToken);
            }, cancellationToken);

            // Nur eine gemeinsame Absenkung schützt Spitzen, ohne die gewählten Pegelverhältnisse zu verändern.
            var pcm = Path.Combine(directory, "protected.wav");
            await Task.Run(() =>
            {
                var peak = Audio.Measure(master, cancellationToken: cancellationToken).TruePeakDbtp;
                using var input = Audio.Open(master, cancellationToken: cancellationToken);
                using var writer = new WaveFileWriter(pcm, WaveFormat.CreateIeeeFloatWaveFormat(Rate, Channels));
                var gain = double.IsFinite(peak) ? Math.Min(1, Math.Pow(10, (-1.01 - peak) / 20)) : 1;
                var buffer = new float[Block * Channels];
                int count;
                while ((count = input.Read(buffer)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    for (var j = 0; j < count * Channels; j++) buffer[j] = (float)(buffer[j] * gain);
                    writer.WriteSamples(buffer, 0, count * Channels);
                }
            }, cancellationToken);
            var integerPcm = Path.Combine(directory, "pcm.wav");
            await Task.Run(() => Audio.Transcode(pcm, integerPcm, new TranscodeOptions
            { Wav = new() { SampleType = NativeSampleType.PcmSigned16 } }, cancellationToken), cancellationToken);
            var output = Path.Combine(directory, "Beitrag." + format);
            switch (format)
            {
                case "mp3":
                    await exporter.ExportMp3Async(integerPcm, output, cancellationToken);
                    await WindowsMp3Normalizer.LimitTruePeakAsync(output, cancellationToken);
                    break;
                case "flac": await exporter.ExportFlacAsync(integerPcm, output, cancellationToken); break;
                default: await exporter.ExportWavAsync(integerPcm, output, cancellationToken); break;
            }
            double duration = await Task.Run(() =>
            {
                using var decoder = Audio.Open(output, cancellationToken: cancellationToken);
                if (decoder.LengthFrames <= 0) throw new InvalidDataException("Die fertige Datei enthält kein Audio.");
                return decoder.LengthFrames / (double)decoder.Format.SampleRate;
            }, cancellationToken);
            foreach (var path in Directory.EnumerateFiles(directory).Where(p => p != output)) File.Delete(path);
            progress?.Report(1);
            return new(output, duration, () => DeleteWorkDirectory(directory));
        }
        catch { DeleteWorkDirectory(directory); throw; }
    }

    private static long SecondsToFrames(double seconds) => checked((long)Math.Round(seconds * Rate));

    private static void Mix(ContributionProject project, List<Prepared> audio, long[] overlaps, string destination, IProgress<double>? progress, CancellationToken token)
    {
        using var writer = new WaveFileWriter(destination, WaveFormat.CreateIeeeFloatWaveFormat(Rate, Channels));
        var buffer = new float[Block * Channels];
        var other = new float[Block * Channels];
        for (var i = 0; i < audio.Count; i++)
        {
            using var current = Audio.Open(audio[i].Path, cancellationToken: token);
            var incoming = i > 0 ? overlaps[i - 1] : 0;
            current.Seek(incoming);
            long position = incoming;
            var bodyEnd = audio[i].Frames - overlaps[i];
            while (position < bodyEnd)
            {
                token.ThrowIfCancellationRequested();
                var count = Read(current, buffer, bodyEnd - position);
                ApplyEdges(buffer, count, audio[i], position, incoming == 0, overlaps[i] == 0);
                writer.WriteSamples(buffer, 0, count * Channels);
                position += count;
            }
            if (overlaps[i] > 0)
            {
                using var next = Audio.Open(audio[i + 1].Path, cancellationToken: token);
                long offset = 0;
                while (offset < overlaps[i])
                {
                    token.ThrowIfCancellationRequested();
                    var count = Read(current, buffer, overlaps[i] - offset);
                    var otherCount = next.Read(other.AsSpan(0, count * Channels));
                    if (otherCount != count) throw new InvalidDataException("Eine Überblendung konnte nicht vollständig gelesen werden.");
                    for (var frame = 0; frame < count; frame++)
                    {
                        var fraction = (offset + frame) / (double)Math.Max(1, overlaps[i] - 1);
                        for (var channel = 0; channel < Channels; channel++)
                        {
                            var n = frame * Channels + channel;
                            buffer[n] = (float)(buffer[n] * audio[i].Gain * Math.Cos(fraction * Math.PI / 2) +
                                other[n] * audio[i + 1].Gain * Math.Sin(fraction * Math.PI / 2));
                        }
                    }
                    writer.WriteSamples(buffer, 0, count * Channels);
                    offset += count;
                }
            }
            else if (i < audio.Count - 1 && project.Parts[i].Transition == AudioTransition.Pause)
            {
                var remaining = SecondsToFrames(project.Parts[i].TransitionSeconds);
                Array.Clear(buffer);
                while (remaining > 0)
                {
                    token.ThrowIfCancellationRequested();
                    var count = (int)Math.Min(Block, remaining);
                    writer.WriteSamples(buffer, 0, count * Channels);
                    remaining -= count;
                }
            }
            progress?.Report(0.5 + 0.3 * (i + 1) / audio.Count);
        }
    }

    private static int Read(IAudioDecoder decoder, float[] buffer, long remaining)
    {
        var count = decoder.Read(buffer.AsSpan(0, (int)Math.Min(Block, remaining) * Channels));
        if (count <= 0) throw new InvalidDataException("Eine Aufnahme ist unvollständig.");
        return count;
    }

    private static void ApplyEdges(float[] samples, int frames, Prepared audio, long offset, bool fadeIn, bool fadeOut)
    {
        var edge = Math.Min(EdgeFrames, audio.Frames / 2);
        for (var frame = 0; frame < frames; frame++)
        {
            var position = offset + frame;
            var gain = audio.Gain;
            if (edge > 0 && fadeIn && position < edge) gain *= position / (double)edge;
            if (edge > 0 && fadeOut && audio.Frames - 1 - position < edge) gain *= (audio.Frames - 1 - position) / (double)edge;
            for (var channel = 0; channel < Channels; channel++) samples[frame * Channels + channel] *= (float)gain;
        }
    }

    public async Task ExportAsync(RenderedContribution rendered, string destinationPath, CancellationToken cancellationToken)
    {
        var destination = Path.GetFullPath(destinationPath);
        foreach (var protectedRoot in new[] { Path.Combine(paths.Root, "media-library"), paths.Projects, Path.Combine(paths.Root, "cache") })
            if (destination.StartsWith(Path.GetFullPath(protectedRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Bibliothek, Projektdateien und Vorschau dürfen nicht durch einen Export ersetzt werden.");
        if (!Path.GetExtension(destination).Equals(Path.GetExtension(rendered.FilePath), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Das Exportformat muss dem vorgehörten Format entsprechen.");
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var source = File.OpenRead(rendered.FilePath))
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                await source.CopyToAsync(output, cancellationToken);
                await output.FlushAsync(cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private void CleanupStaleRenders()
    {
        if (!Directory.Exists(CacheRoot)) return;
        foreach (var directory in new DirectoryInfo(CacheRoot).EnumerateDirectories())
            if (Guid.TryParseExact(directory.Name, "N", out _) && (directory.Attributes & FileAttributes.ReparsePoint) == 0 &&
                directory.CreationTimeUtc < DateTime.UtcNow.AddDays(-1) && !ActiveDirectories.ContainsKey(directory.FullName))
                DeleteWorkDirectory(directory.FullName);
    }

    private void DeleteWorkDirectory(string directory)
    {
        // Ausschließlich eigene Arbeitsverzeichnisse entfernen; kurz verzögert freigegebene Playerdateien später bereinigen.
        if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(directory)), Path.GetFullPath(CacheRoot), StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParseExact(Path.GetFileName(directory), "N", out _)) throw new IOException("Ungültiges Audio-Arbeitsverzeichnis.");
        ActiveDirectories.TryRemove(directory, out _);
        try { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
