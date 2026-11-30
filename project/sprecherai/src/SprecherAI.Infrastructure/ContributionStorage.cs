using System.Security.Cryptography;
using System.Text.Json;
using OneAudio;
using SprecherAI.Application;

namespace SprecherAI.Infrastructure;

internal static class ContributionJson
{
    internal static async Task<T> ReadAsync<T>(string path, CancellationToken token)
    {
        await using var stream = File.OpenRead(path);
        if (stream.Length > 16 * 1024 * 1024) throw new InvalidDataException("Die gespeicherte Datei ist zu groß.");
        return await JsonSerializer.DeserializeAsync<T>(stream, cancellationToken: token)
            ?? throw new InvalidDataException("Die gespeicherte Datei ist leer oder ungültig.");
    }

    internal static async Task WriteAsync<T>(string path, T value, CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16384, true))
            {
                await JsonSerializer.SerializeAsync(stream, value, cancellationToken: token);
                if (stream.Length > 16 * 1024 * 1024) throw new InvalidDataException("Die gespeicherte Datei ist zu groß.");
                await stream.FlushAsync(token);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public sealed class JsonMediaLibrary(IPathProvider paths) : IMediaLibrary
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private string Root => Path.Combine(paths.Root, "media-library");
    private string Index => Path.Combine(Root, "index.json");
    private sealed record LibraryFile(int Version, IReadOnlyList<LibraryMedia> Media);

    public async Task<IReadOnlyList<LibraryMedia>> ReadAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try { return await ReadCoreAsync(cancellationToken); }
        finally { gate.Release(); }
    }

    private async Task<IReadOnlyList<LibraryMedia>> ReadCoreAsync(CancellationToken token)
    {
        if (!File.Exists(Index)) return [];
        var saved = await ContributionJson.ReadAsync<LibraryFile>(Index, token);
        if (saved.Version != 1 || saved.Media is null || saved.Media.Count > 100000 ||
            saved.Media.Any(m => m is null) || saved.Media.Select(m => m.Id).Distinct().Count() != saved.Media.Count)
            throw new InvalidDataException("Die Medienbibliothek ist beschädigt. Die Datei bleibt erhalten.");
        foreach (var media in saved.Media)
        {
            ResolvePath(media);
            if (media.Id == Guid.Empty || string.IsNullOrWhiteSpace(media.Name) || media.Name.Length > 200 ||
                !double.IsFinite(media.DurationSeconds) || media.DurationSeconds <= 0 ||
                media.Sha256 is null || media.Sha256.Length != 64 || media.Sha256.Any(c => !Uri.IsHexDigit(c)))
                throw new InvalidDataException("Ein Bibliothekseintrag ist ungültig.");
            if (media.Speech is { } speech) ContributionValidation.Validate(speech);
        }
        return saved.Media;
    }

    public string ResolvePath(LibraryMedia media)
    {
        var extension = Path.GetExtension(media.FileName ?? string.Empty).ToLowerInvariant();
        if (extension is not (".mp3" or ".wav" or ".flac") || media.FileName != media.Id.ToString("N") + extension)
            throw new InvalidDataException("Der Medienpfad ist ungültig.");
        return Path.Combine(Root, media.FileName);
    }

    public async Task<LibraryMedia> ImportAsync(string sourcePath, string name, SpeechRecipe? speech, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200) throw new ArgumentException("Bitte einen Namen mit höchstens 200 Zeichen angeben.");
        if (speech is not null) ContributionValidation.Validate(speech);
        var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        if (extension is not (".mp3" or ".wav" or ".flac")) throw new InvalidDataException("Bitte eine MP3-, WAV- oder FLAC-Datei auswählen.");
        await gate.WaitAsync(cancellationToken);
        string? temporary = null;
        string? addedFile = null;
        try
        {
            var media = (await ReadCoreAsync(cancellationToken)).ToList();
            Directory.CreateDirectory(Root);
            temporary = Path.Combine(Root, Guid.NewGuid().ToString("N") + ".import" + extension);
            await using (var input = File.OpenRead(sourcePath))
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                await input.CopyToAsync(output, cancellationToken);
            // Die Kopie vollständig dekodieren: Dateiendung und Metadaten allein belegen kein verwendbares Audio.
            var duration = await Task.Run(() =>
            {
                using var decoder = Audio.Open(temporary, cancellationToken: cancellationToken);
                var buffer = new float[4096 * decoder.Format.Channels];
                long frames = 0;
                int count;
                while ((count = decoder.Read(buffer)) > 0) { cancellationToken.ThrowIfCancellationRequested(); frames += count; }
                if (frames == 0) throw new InvalidDataException("Die Datei enthält kein Audio.");
                return frames / (double)decoder.Format.SampleRate;
            }, cancellationToken);
            string hash;
            await using (var input = File.OpenRead(temporary)) hash = Convert.ToHexString(await SHA256.HashDataAsync(input, cancellationToken));
            var existing = media.FirstOrDefault(m => m.Sha256 == hash && File.Exists(ResolvePath(m)));
            if (existing is not null) return existing;
            var id = Guid.NewGuid();
            var entry = new LibraryMedia(id, name.Trim(), id.ToString("N") + extension, hash, duration, speech);
            addedFile = ResolvePath(entry);
            File.Move(temporary, addedFile);
            media.Add(entry);
            await ContributionJson.WriteAsync(Index, new LibraryFile(1, media), cancellationToken);
            addedFile = null;
            return entry;
        }
        finally
        {
            if (temporary is not null && File.Exists(temporary)) File.Delete(temporary);
            if (addedFile is not null && File.Exists(addedFile)) File.Delete(addedFile);
            gate.Release();
        }
    }
}

public sealed class JsonContributionStore(IPathProvider paths) : IContributionStore
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private string Root => Path.Combine(paths.Projects, "contributions");
    private sealed record ProjectFile(int Version, ContributionProject Project);

    private static async Task<ContributionProject> ReadAsync(string path, CancellationToken token)
    {
        var saved = await ContributionJson.ReadAsync<ProjectFile>(path, token);
        if (saved.Version != 1 || saved.Project is null) throw new InvalidDataException("Die Beitragsdatei ist ungültig.");
        ContributionValidation.Validate(saved.Project);
        if (Path.GetFileNameWithoutExtension(path) != saved.Project.Id.ToString("N")) throw new InvalidDataException("Die Beitragskennung stimmt nicht.");
        return saved.Project;
    }

    public async Task<IReadOnlyList<ContributionProject>> ReadAllAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!Directory.Exists(Root)) return [];
            var projects = new List<ContributionProject>();
            foreach (var path in Directory.EnumerateFiles(Root, "*.json")) projects.Add(await ReadAsync(path, cancellationToken));
            return projects.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
        finally { gate.Release(); }
    }

    public async Task SaveAsync(ContributionProject project, CancellationToken cancellationToken)
    {
        ContributionValidation.Validate(project);
        await gate.WaitAsync(cancellationToken);
        try
        {
            var path = Path.Combine(Root, project.Id.ToString("N") + ".json");
            if (File.Exists(path)) await ReadAsync(path, cancellationToken);
            await ContributionJson.WriteAsync(path, new ProjectFile(1, project), cancellationToken);
        }
        finally { gate.Release(); }
    }
}
