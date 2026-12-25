using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PCOptimizer.Core;

/// <summary>
/// Base per le impostazioni reversibili: legge gli originali, li salva, scrive, verifica.
/// Se qualcosa va storto a metà, rimette i valori di partenza.
/// </summary>
public abstract class SettingFix : Fix
{
    /// <summary>Messaggio mostrato quando serve un passo in più per vedere l'effetto.</summary>
    public string? AfterApply { get; init; }

    protected abstract Dictionary<string, string?> ReadCurrent();
    protected abstract void WriteTarget(IProgress<string> log);
    protected abstract void Restore(IReadOnlyDictionary<string, string?> originals);

    public override Task<string> ApplyAsync(BackupStore backups, IProgress<string> log) => Task.Run(() =>
    {
        var before = ReadCurrent();
        var created = backups.SaveIfMissing(Id, before);
        try
        {
            WriteTarget(log);
            if (GetStatus().State != FixState.Applied)
                throw new FixException("Windows non ha accettato la modifica.");
        }
        catch
        {
            Restore(before);
            if (created) backups.Remove(Id);
            throw;
        }
        return AfterApply is null ? "Impostazione applicata." : $"Impostazione applicata. {AfterApply}";
    });

    public override bool CanRevert(BackupStore backups) => backups.Has(Id);

    public override Task<string> RevertAsync(BackupStore backups) => Task.Run(() =>
    {
        Restore(backups.Get(Id) ?? throw new FixException("Nessun valore originale salvato."));
        backups.Remove(Id);
        return "Valori originali ripristinati.";
    });
}

/// <summary>Una voce del registro, numerica (DWORD) o di testo (REG_SZ) secondo il tipo di Target.</summary>
/// <param name="WhenMissing">Valore che Windows assume se la voce non esiste.</param>
public sealed record RegistryEntry(RegistryHive Hive, string Path, string Name, object Target, object? WhenMissing = null)
{
    /// <summary>Altro valore già valido (per esempio più restrittivo): se presente non viene toccato.</summary>
    public object? AlsoAccepted { get; init; }

    public bool IsSatisfied()
    {
        var current = Read() ?? WhenMissing;
        return current is not null && (current.Equals(Target) || current.Equals(AlsoAccepted));
    }

    public string Key => $@"{Hive}\{Path}\{Name}";

    public object? Read()
    {
        using var root = RegistryKey.OpenBaseKey(Hive, RegistryView.Registry64);
        using var key = root.OpenSubKey(Path);
        return key?.GetValue(Name) switch
        {
            null => null,
            int value when Target is int => value,
            string value when Target is string => value,
            _ => throw new FixException($"Il valore {Name} ha un formato inatteso: non lo modifico."),
        };
    }

    public void Write(object? value)
    {
        using var root = RegistryKey.OpenBaseKey(Hive, RegistryView.Registry64);
        if (value is not null)
        {
            using var key = root.CreateSubKey(Path, writable: true);
            key.SetValue(Name, value, value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
        }
        else
        {
            using var key = root.OpenSubKey(Path, writable: true);
            key?.DeleteValue(Name, throwOnMissingValue: false);
        }
    }

    /// <summary>Riscrive un originale salvato come testo nel backup.</summary>
    public void Restore(string? saved) => Write(saved is null ? null : Target is int ? int.Parse(saved) : saved);
}

public sealed class RegistryFix : SettingFix
{
    public required IReadOnlyList<RegistryEntry> Values { get; init; }

    public override FixStatus GetStatus()
    {
        try
        {
            return new(Values.All(v => v.IsSatisfied()) ? FixState.Applied : FixState.NotApplied);
        }
        catch (FixException e)
        {
            return new(FixState.Unavailable, e.Message);
        }
    }

    protected override Dictionary<string, string?> ReadCurrent() =>
        Values.ToDictionary(v => v.Key, v => v.Read()?.ToString());

    protected override void WriteTarget(IProgress<string> log)
    {
        foreach (var v in Values)
        {
            if (v.AlsoAccepted is not null && v.IsSatisfied()) continue;
            log.Report($"{v.Key} = {v.Target}");
            v.Write(v.Target);
        }
        Native.NotifySettingsChanged();
    }

    // Si ripristinano solo le voci dichiarate nel catalogo, mai percorsi letti dal file.
    protected override void Restore(IReadOnlyDictionary<string, string?> originals)
    {
        foreach (var v in Values)
            if (originals.TryGetValue(v.Key, out var text))
                v.Restore(text);
        Native.NotifySettingsChanged();
    }
}

public sealed class AnimationsFix : SettingFix
{
    public override FixStatus GetStatus() =>
        new(Native.GetAnimations() ? FixState.NotApplied : FixState.Applied);

    protected override Dictionary<string, string?> ReadCurrent() =>
        new() { ["animations"] = Native.GetAnimations().ToString() };

    protected override void WriteTarget(IProgress<string> log) => Native.SetAnimations(false);

    protected override void Restore(IReadOnlyDictionary<string, string?> originals) =>
        Native.SetAnimations(originals["animations"] == bool.TrueString);
}

public sealed class PowerPlanFix : SettingFix
{
    private static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

    public override FixStatus GetStatus()
    {
        if (Native.GetPowerPlan() == HighPerformance) return new(FixState.Applied);
        return Native.PowerPlanExists(HighPerformance)
            ? new(FixState.NotApplied)
            : new(FixState.Unavailable, "Il produttore non ha incluso questa combinazione. Usa Impostazioni > Sistema > Alimentazione.");
    }

    protected override Dictionary<string, string?> ReadCurrent() =>
        new() { ["plan"] = Native.GetPowerPlan().ToString() };

    protected override void WriteTarget(IProgress<string> log) => Native.SetPowerPlan(HighPerformance);

    protected override void Restore(IReadOnlyDictionary<string, string?> originals) =>
        Native.SetPowerPlan(Guid.Parse(originals["plan"]!));
}

internal static partial class Native
{
    private const uint GetClientAreaAnimation = 0x1042, SetClientAreaAnimation = 0x1043, UpdateAndNotify = 0x3;

    [LibraryImport("user32", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint action, uint param, nint value, uint flags);

    [LibraryImport("user32", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfoGet(uint action, uint param, out int value, uint flags);

    [LibraryImport("user32", EntryPoint = "SendMessageTimeoutW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint SendMessageTimeout(nint window, uint message, nint w, string l, uint flags, uint timeout, out nint result);

    [LibraryImport("shell32")]
    private static partial void SHChangeNotify(int eventId, uint flags, nint item1, nint item2);

    [LibraryImport("powrprof")]
    private static partial uint PowerGetActiveScheme(nint root, out nint scheme);

    [LibraryImport("powrprof")]
    private static partial uint PowerSetActiveScheme(nint root, in Guid scheme);

    [LibraryImport("powrprof")]
    private static partial uint PowerEnumerate(nint root, nint scheme, nint subgroup, uint access, uint index, out Guid buffer, ref uint size);

    [LibraryImport("kernel32")]
    private static partial nint LocalFree(nint memory);

    public static bool GetAnimations() =>
        SystemParametersInfoGet(GetClientAreaAnimation, 0, out var on, 0)
            ? on != 0
            : throw new System.ComponentModel.Win32Exception();

    public static void SetAnimations(bool on)
    {
        if (!SystemParametersInfo(SetClientAreaAnimation, 0, on ? 1 : 0, UpdateAndNotify))
            throw new System.ComponentModel.Win32Exception();
    }

    /// <summary>Avvisa il desktop di rileggere tema e opzioni di Esplora file.</summary>
    public static void NotifySettingsChanged()
    {
        SendMessageTimeout(0xffff, 0x001A, 0, "ImmersiveColorSet", 0x2, 200, out _);
        SHChangeNotify(0x08000000, 0, 0, 0);
    }

    public static Guid GetPowerPlan()
    {
        var error = PowerGetActiveScheme(0, out var pointer);
        if (error != 0) throw new System.ComponentModel.Win32Exception((int)error);
        try { return Marshal.PtrToStructure<Guid>(pointer); }
        finally { LocalFree(pointer); }
    }

    public static void SetPowerPlan(Guid plan)
    {
        var error = PowerSetActiveScheme(0, plan);
        if (error != 0) throw new System.ComponentModel.Win32Exception((int)error);
    }

    public static bool PowerPlanExists(Guid plan)
    {
        uint size = 16;
        for (uint i = 0; PowerEnumerate(0, 0, 0, 16, i, out var found, ref size) == 0; i++, size = 16)
            if (found == plan) return true;
        return false;
    }
}
