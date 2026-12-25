using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace PCOptimizer.Core;

/// <summary>Esegue uno strumento ufficiale di Windows e ne riporta l'esito reale.</summary>
public sealed class CommandFix : Fix
{
    public required string FileName { get; init; }
    public required IReadOnlyList<string> Arguments { get; init; }
    public Encoding? OutputEncoding { get; init; }
    public required string Success { get; init; }
    /// <summary>Messaggi per codici di uscita noti diversi da zero.</summary>
    public IReadOnlyDictionary<int, string> KnownFailures { get; init; } = new Dictionary<int, string>();

    public override FixStatus GetStatus() =>
        File.Exists(FileName) ? new(FixState.Ready) : new(FixState.Unavailable, "Strumento non presente su questo PC.");

    public override async Task<string> ApplyAsync(BackupStore backups, IProgress<string> log)
    {
        var code = await ProcessRunner.RunAsync(FileName, Arguments, log, OutputEncoding);
        // 3010 = riuscito, serve un riavvio.
        if (code == 3010) return $"{Success} Riavvia il PC per completare.";
        if (code == 0) return Success;
        throw new FixException(KnownFailures.GetValueOrDefault(code) ?? $"Lo strumento è terminato con il codice {code}. Controlla il registro attività.");
    }
}

public static class ProcessRunner
{
    // Percorsi assoluti: un eseguibile omonimo nella cartella dell'app non deve mai essere lanciato.
    public static string System32(string relative) => Path.Combine(Environment.SystemDirectory, relative);

    public static readonly string PowerShell = System32(@"WindowsPowerShell\v1.0\powershell.exe");

    public static string[] PowerShellArgs(string script) => ["-NoProfile", "-NonInteractive", "-Command", script];

    private static readonly Encoding Oem = GetOem();

    private static Encoding GetOem()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(CultureInfo.InstalledUICulture.TextInfo.OEMCodePage);
    }

    public static async Task<int> RunAsync(string file, IReadOnlyList<string> args, IProgress<string> log, Encoding? encoding = null)
    {
        var info = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = encoding ?? Oem,
            StandardErrorEncoding = encoding ?? Oem,
            WorkingDirectory = Environment.SystemDirectory,
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);

        using var process = Process.Start(info) ?? throw new FixException($"Impossibile avviare {Path.GetFileName(file)}.");
        await Task.WhenAll(PumpAsync(process.StandardOutput), PumpAsync(process.StandardError));
        await process.WaitForExitAsync();
        return process.ExitCode;

        async Task PumpAsync(StreamReader reader)
        {
            while (await reader.ReadLineAsync() is { } line)
                if (line.Trim() is { Length: > 0 } text) log.Report(text);
        }
    }
}
