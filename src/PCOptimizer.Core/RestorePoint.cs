using System.ComponentModel;
using System.Diagnostics;

namespace PCOptimizer.Core;

/// <summary>Crea un punto di ripristino di Windows, chiedendo l'accesso amministratore se manca.</summary>
public static class RestorePoint
{
    public const string Success = "Punto di ripristino creato.";

    // Windows segnala con un avviso, non con un errore, il limite di un punto ogni 24 ore.
    public static readonly string[] Arguments = ProcessRunner.PowerShellArgs(
        "Checkpoint-Computer -Description 'PC Optimizer' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop -WarningVariable w; if($w){exit 20}");

    public static readonly IReadOnlyDictionary<int, string> Failures = new Dictionary<int, string>
    {
        [1] = "Punto di ripristino non creato. Controlla che la Protezione sistema sia attiva per il disco C:.",
        [20] = "Windows ne crea al massimo uno ogni 24 ore: ne esiste già uno recente.",
    };

    /// <exception cref="FixException">Il punto non è stato creato; il messaggio spiega perché.</exception>
    public static async Task CreateAsync(bool isAdmin, IProgress<string> log)
    {
        var code = isAdmin
            ? await ProcessRunner.RunAsync(ProcessRunner.PowerShell, Arguments, log)
            : await RunElevatedAsync();
        if (code != 0)
            throw new FixException(Failures.GetValueOrDefault(code) ?? $"Punto di ripristino non creato (codice {code}).");
    }

    private static async Task<int> RunElevatedAsync()
    {
        var info = new ProcessStartInfo(ProcessRunner.PowerShell)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        foreach (var argument in Arguments) info.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(info) ?? throw new FixException("Impossibile avviare la creazione del punto di ripristino.");
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            throw new FixException("Punto di ripristino non creato: la richiesta di accesso amministratore è stata annullata.");
        }
    }
}
