using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PCOptimizer.Core;

public sealed record CleanupResult(long Bytes, int Files, int Skipped);

/// <summary>Cancellazione prudente: non segue collegamenti, salta i file recenti o in uso.</summary>
public static class SafeCleaner
{
    /// <summary>
    /// Rifiuta cartelle che contengono dati personali o di sistema.
    /// Serve soprattutto quando il percorso arriva da una variabile d'ambiente come TEMP.
    /// </summary>
    public static bool IsSafeRoot(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return false;
        var root = WithSlash(Path.GetFullPath(path));
        if (root.StartsWith(@"\\") || string.Equals(root, Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase)) return false;

        return !new[]
        {
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Windows, Environment.SpecialFolder.System,
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.MyDocuments,
            Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyPictures,
            Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos,
        }
        .Select(Environment.GetFolderPath)
        .Where(p => p.Length > 0)
        .Any(p => WithSlash(p).StartsWith(root, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Come <see cref="IsSafeRoot"/>, e in più il nome deve essere davvero quello di una cartella temporanea.</summary>
    public static bool IsSafeTempRoot(string path) =>
        IsSafeRoot(path) && Path.GetFullPath(path).Split('\\').Any(p =>
            p.Equals("temp", StringComparison.OrdinalIgnoreCase) || p.Equals("tmp", StringComparison.OrdinalIgnoreCase));

    public static bool CanRead(string path)
    {
        try { Directory.EnumerateFileSystemEntries(path).Any(); return true; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public static CleanupResult Measure(string root, TimeSpan minAge) => Walk(root, minAge, delete: false);

    public static CleanupResult Clean(string root, TimeSpan minAge) => Walk(root, minAge, delete: true);

    private static CleanupResult Walk(string root, TimeSpan minAge, bool delete)
    {
        if (!IsSafeRoot(root)) throw new FixException($"Cartella non sicura da pulire: {root}");
        var directory = new DirectoryInfo(root);
        if (!directory.Exists) return new(0, 0, 0);
        if (IsLink(directory)) throw new FixException($"La cartella è un collegamento, non la tocco: {root}");

        long bytes = 0;
        int files = 0, skipped = 0;
        var cutoff = DateTime.UtcNow - minAge;
        Visit(directory);
        return new(bytes, files, skipped);

        void Visit(DirectoryInfo current)
        {
            FileSystemInfo[] entries;
            try { entries = current.GetFileSystemInfos(); }
            catch (Exception e) when (IsAccessError(e)) { skipped++; return; }

            foreach (var entry in entries)
            {
                try
                {
                    if (IsLink(entry)) continue;
                    // Dopo la visita la data di modifica della cartella cambia: va letta prima.
                    var old = IsOld(entry, cutoff);
                    if (entry is DirectoryInfo child)
                    {
                        Visit(child);
                        if (delete && old && !child.EnumerateFileSystemInfos().Any()) child.Delete();
                    }
                    else if (entry is FileInfo file && old)
                    {
                        var length = file.Length;
                        if (delete) file.Delete();
                        bytes += length;
                        files++;
                    }
                }
                catch (Exception e) when (IsAccessError(e)) { skipped++; }
            }
        }
    }

    private static bool IsLink(FileSystemInfo entry) => entry.Attributes.HasFlag(FileAttributes.ReparsePoint);

    // Si guarda anche la creazione: gli installer estraggono file con data di modifica vecchia.
    private static bool IsOld(FileSystemInfo entry, DateTime cutoff) =>
        entry.LastWriteTimeUtc <= cutoff && entry.CreationTimeUtc <= cutoff;

    private static bool IsAccessError(Exception e) => e is IOException or UnauthorizedAccessException;

    private static string WithSlash(string path) => path.TrimEnd('\\') + '\\';
}

public class CleanupFix : Fix
{
    public required IReadOnlyList<string> Roots { get; init; }
    public TimeSpan MinAge { get; init; } = TimeSpan.Zero;
    public bool TempOnly { get; init; }
    public override bool DeletesFiles => true;

    public override FixStatus GetStatus()
    {
        if (TempOnly && Roots.FirstOrDefault(r => !SafeCleaner.IsSafeTempRoot(r)) is { } unsafeRoot)
            return new(FixState.Unavailable, $"\"{unsafeRoot}\" non sembra una cartella temporanea: per sicurezza non la tocco.");
        if (!Roots.Where(Directory.Exists).All(SafeCleaner.CanRead))
            return new(FixState.Ready, "Dimensione visibile solo come amministratore");
        try { return new(FixState.Ready, Bytes: Roots.Sum(r => SafeCleaner.Measure(r, MinAge).Bytes)); }
        catch (FixException e) { return new(FixState.Unavailable, e.Message); }
    }

    public override Task<string> ApplyAsync(BackupStore backups, IProgress<string> log) => Task.Run(() => Clean(log));

    protected string Clean(IProgress<string> log)
    {
        if (TempOnly && !Roots.All(SafeCleaner.IsSafeTempRoot))
            throw new FixException("La cartella non sembra temporanea: operazione annullata.");
        long bytes = 0;
        int files = 0, skipped = 0;
        foreach (var root in Roots)
        {
            log.Report($"Pulizia di {root}");
            var result = SafeCleaner.Clean(root, MinAge);
            bytes += result.Bytes;
            files += result.Files;
            skipped += result.Skipped;
        }
        var text = $"Liberati {Format.Bytes(bytes)} ({files} file).";
        return skipped == 0 ? text : $"{text} {skipped} elementi in uso o protetti sono stati lasciati al loro posto.";
    }
}

/// <summary>Cache di Windows Update: va svuotata a servizi fermi, e mai con un aggiornamento in sospeso.</summary>
public sealed class UpdateCacheFix : CleanupFix
{
    private static bool RebootPending()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        return key is not null;
    }

    public override FixStatus GetStatus() => RebootPending()
        ? new(FixState.Unavailable, "C'è un aggiornamento in attesa: riavvia il PC e riprova.")
        : base.GetStatus();

    public override async Task<string> ApplyAsync(BackupStore backups, IProgress<string> log)
    {
        if (RebootPending()) throw new FixException("C'è un aggiornamento in attesa: riavvia il PC e riprova.");
        var running = new List<string>();
        try
        {
            foreach (var service in new[] { "wuauserv", "bits" })
            {
                if (await PowerShellAsync($"if((Get-Service {service}).Status -eq 'Stopped'){{exit 3}}", log) == 3) continue;
                running.Add(service);
                log.Report($"Arresto temporaneo di {service}");
                if (await PowerShellAsync($"Stop-Service {service} -Force -ErrorAction Stop", log) != 0)
                    throw new FixException($"Non riesco a fermare il servizio {service}. Riprova più tardi.");
            }
            return await Task.Run(() => Clean(log));
        }
        finally
        {
            foreach (var service in running)
                if (await PowerShellAsync($"Start-Service {service} -ErrorAction Stop", log) != 0)
                    log.Report($"Attenzione: {service} non è ripartito. Riavvia il PC per riattivarlo.");
        }
    }

    private static Task<int> PowerShellAsync(string script, IProgress<string> log) =>
        ProcessRunner.RunAsync(ProcessRunner.PowerShell, ProcessRunner.PowerShellArgs(script), log);
}

public sealed partial class RecycleBinFix : Fix
{
    public override bool DeletesFiles => true;

    [StructLayout(LayoutKind.Sequential)]
    private struct BinInfo { public uint Size; public long Bytes; public long Items; }

    [LibraryImport("shell32", EntryPoint = "SHQueryRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHQueryRecycleBin(string? root, ref BinInfo info);

    [LibraryImport("shell32", EntryPoint = "SHEmptyRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHEmptyRecycleBin(nint window, string? root, uint flags);

    private static BinInfo Query()
    {
        var info = new BinInfo { Size = (uint)Marshal.SizeOf<BinInfo>() };
        Marshal.ThrowExceptionForHR(SHQueryRecycleBin(null, ref info));
        return info;
    }

    public override FixStatus GetStatus()
    {
        var info = Query();
        return new(FixState.Ready, $"{info.Items} elementi", info.Bytes);
    }

    public override Task<string> ApplyAsync(BackupStore backups, IProgress<string> log) => Task.Run(() =>
    {
        var info = Query();
        if (info.Items == 0) return "Il Cestino era già vuoto.";
        Marshal.ThrowExceptionForHR(SHEmptyRecycleBin(0, null, 0x7)); // la conferma è già stata chiesta dall'app
        return $"Liberati {Format.Bytes(info.Bytes)} ({info.Items} elementi).";
    });
}

public static class Format
{
    public static string Bytes(long bytes)
    {
        string[] units = ["byte", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return unit == 0 ? $"{bytes} byte" : $"{value:0.#} {units[unit]}";
    }
}
