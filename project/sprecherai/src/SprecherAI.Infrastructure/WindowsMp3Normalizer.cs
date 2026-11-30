using System.Diagnostics;
using System.Text.Json;

namespace SprecherAI.Infrastructure;

internal static class WindowsMp3Normalizer
{
    public static async Task NormalizeAsync(string filePath, CancellationToken cancellationToken)
        => await RunAsync(filePath, ["-r", "-k", "-d", "0"], cancellationToken);

    internal static async Task LimitTruePeakAsync(string filePath, CancellationToken cancellationToken)
    {
        var peak = await Task.Run(() => OneAudio.Audio.Measure(filePath, cancellationToken: cancellationToken).TruePeakDbtp, cancellationToken);
        if (!double.IsFinite(peak) || peak <= -1) return;
        var steps = (int)Math.Ceiling((peak + 1.01) / 1.50514997832);
        await RunAsync(filePath, ["-g", (-steps).ToString(System.Globalization.CultureInfo.InvariantCulture), "-k"], cancellationToken);
        var confirmed = await Task.Run(() => OneAudio.Audio.Measure(filePath, cancellationToken: cancellationToken).TruePeakDbtp, cancellationToken);
        if (confirmed > -1) throw new InvalidDataException("Der MP3-Spitzenpegel konnte nicht sicher begrenzt werden.");
    }

    private static async Task RunAsync(string filePath, string[] arguments, CancellationToken cancellationToken)
    {
        var executable = Path.Combine(AppContext.BaseDirectory, "tools", "mp3rgain.exe");
        if (!File.Exists(executable))
            throw new FileNotFoundException("Das mitgelieferte MP3-Pegelwerkzeug fehlt. Bitte SprecherAI erneut installieren.");

        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(filePath)!
        };
        // ReplayGain 1.0: 89 dB, ohne Zielaufschlag; Spitzen dürfen nicht übersteuern.
        foreach (var argument in arguments.Concat(["-j", "1", "-o", "json", Path.GetFileName(filePath)]))
            startInfo.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = startInfo };
        cancellation.Token.ThrowIfCancellationRequested();
        process.Start();
        EventHandler stopAtExit = (_, _) => StopProcess(process);
        AppDomain.CurrentDomain.ProcessExit += stopAtExit;
        try
        {
            await ReadResultAsync(process, cancellationToken, cancellation.Token);
        }
        finally { AppDomain.CurrentDomain.ProcessExit -= stopAtExit; }
    }

    private static async Task ReadResultAsync(Process process, CancellationToken cancellationToken, CancellationToken operationToken)
    {
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync(operationToken);
        }
        catch (OperationCanceledException)
        {
            StopProcess(process);
            await process.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(output, error);
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException("Die MP3-Pegelanpassung hat zu lange gedauert.");
        }
        var json = await output;
        await error;
        cancellationToken.ThrowIfCancellationRequested();
        if (process.ExitCode != 0)
            throw new InvalidDataException("Die MP3 konnte nicht auf den Zielpegel von 89 dB angepasst werden.");
        using var result = JsonDocument.Parse(json);
        if (!result.RootElement.TryGetProperty("files", out var files) || files.GetArrayLength() != 1 ||
            !files[0].TryGetProperty("status", out var status) || status.GetString() != "success")
            throw new InvalidDataException("Das MP3-Pegelwerkzeug hat keinen erfolgreichen Export bestätigt.");
    }

    private static void StopProcess(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) when (process.HasExited) { }
    }
}
