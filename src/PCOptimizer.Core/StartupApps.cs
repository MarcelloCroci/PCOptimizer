using System.Security;
using Microsoft.Win32;

namespace PCOptimizer.Core;

public sealed record StartupApp(string Name, string Command, bool Enabled, RegistryHive Hive, string ApprovedKey)
{
    public bool RequiresAdmin => Hive == RegistryHive.LocalMachine;
    /// <summary>L'icona di Sicurezza di Windows deve restare attiva.</summary>
    public bool Protected => Name.Equals("SecurityHealth", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Attiva e disattiva i programmi all'avvio come fa Gestione attività:
/// la voce resta al suo posto, cambia solo l'interruttore in StartupApproved.
/// </summary>
public static class StartupApps
{
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";

    public static List<StartupApp> List()
    {
        var apps = new List<StartupApp>();
        FromRegistry(RegistryHive.CurrentUser, Run, "Run");
        FromRegistry(RegistryHive.LocalMachine, Run, "Run");
        FromRegistry(RegistryHive.LocalMachine, Run32, "Run32");
        FromFolder(RegistryHive.CurrentUser, Environment.SpecialFolder.Startup);
        FromFolder(RegistryHive.LocalMachine, Environment.SpecialFolder.CommonStartup);
        return [.. apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];

        void FromRegistry(RegistryHive hive, string path, string approved)
        {
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = root.OpenSubKey(path);
            foreach (var name in key?.GetValueNames() ?? [])
                if (name.Length > 0 && key!.GetValue(name) is string command && command.Length > 0)
                    apps.Add(new(name, command, IsEnabled(root, Approved + approved, name), hive, Approved + approved));
        }

        void FromFolder(RegistryHive hive, Environment.SpecialFolder folder)
        {
            var path = Environment.GetFolderPath(folder);
            if (!Directory.Exists(path)) return;
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            foreach (var file in Directory.EnumerateFiles(path))
            {
                var name = Path.GetFileName(file);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                apps.Add(new(name, file, IsEnabled(root, Approved + "StartupFolder", name), hive, Approved + "StartupFolder"));
            }
        }
    }

    public static void SetEnabled(StartupApp app, bool enabled)
    {
        if (app.Protected && !enabled) throw new FixException("Sicurezza di Windows deve restare attiva all'avvio.");
        try
        {
            using var root = RegistryKey.OpenBaseKey(app.Hive, RegistryView.Registry64);
            using var key = root.CreateSubKey(app.ApprovedKey, writable: true);
            key.SetValue(app.Name, Encode(enabled, DateTime.UtcNow), RegistryValueKind.Binary);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException)
        {
            throw new FixException("Questa voce vale per tutti gli utenti: serve l'accesso come amministratore.");
        }
    }

    // 12 byte: stato (pari = attivo, dispari = disattivato) + data di disattivazione.
    public static byte[] Encode(bool enabled, DateTime utcNow)
    {
        var data = new byte[12];
        data[0] = (byte)(enabled ? 2 : 3);
        if (!enabled) BitConverter.GetBytes(utcNow.ToFileTimeUtc()).CopyTo(data, 4);
        return data;
    }

    public static bool Decode(byte[]? data) => data is not { Length: > 0 } || data[0] % 2 == 0;

    private static bool IsEnabled(RegistryKey root, string path, string name)
    {
        using var key = root.OpenSubKey(path);
        return Decode(key?.GetValue(name) as byte[]);
    }
}
