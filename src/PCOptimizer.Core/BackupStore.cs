using System.Text.Json;

namespace PCOptimizer.Core;

/// <summary>
/// Conserva su disco i valori originali, così il ripristino funziona anche dopo un riavvio.
/// Un valore null significa "la voce non esisteva".
/// </summary>
public sealed class BackupStore
{
    private readonly string _file;
    private readonly Dictionary<string, Dictionary<string, string?>> _data;

    public BackupStore(string directory)
    {
        Directory.CreateDirectory(directory);
        _file = Path.Combine(directory, "backup.json");
        _data = Load();
    }

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCOptimizer");

    public bool Has(string fixId) => _data.ContainsKey(fixId);

    public IReadOnlyDictionary<string, string?>? Get(string fixId) => _data.GetValueOrDefault(fixId);

    /// <summary>Salva gli originali. Un backup già presente non viene mai sovrascritto.</summary>
    /// <returns>true se il backup è stato creato ora.</returns>
    public bool SaveIfMissing(string fixId, Dictionary<string, string?> originals)
    {
        if (!_data.TryAdd(fixId, originals)) return false;
        try { Write(); }
        catch { _data.Remove(fixId); throw; }
        return true;
    }

    public void Remove(string fixId)
    {
        if (_data.Remove(fixId)) Write();
    }

    private Dictionary<string, Dictionary<string, string?>> Load()
    {
        if (!File.Exists(_file)) return [];
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string?>>>(File.ReadAllText(_file)) ?? [];
        }
        catch (JsonException)
        {
            // File danneggiato: lo si conserva per un eventuale recupero manuale.
            File.Move(_file, $"{_file}.{DateTime.Now:yyyyMMddHHmmss}.bad", overwrite: true);
            return [];
        }
    }

    private void Write()
    {
        var temp = _file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_data, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, _file, overwrite: true);
    }
}
