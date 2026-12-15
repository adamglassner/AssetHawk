using System.IO;
using System.Text.Json;
using AssetHawk.Models;

namespace AssetHawk.Services;

/// <summary>
/// The asset list, saved as JSON (default %AppData%\AssetHawk\assets.json). Every change is written straight away:
/// to a temporary file first, then swapped in, keeping the previous copy as assets.json.bak.
/// </summary>
public static class AssetStore
{
    private sealed class FileModel
    {
        public int Version { get; set; } = 2;
        /// <summary>Your own statuses (besides the built-in ones), in the order they were added.</summary>
        public List<string> CustomStatuses { get; set; } = [];
        public List<Asset> Assets { get; set; } = [];
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private static List<Asset> _assets = [];
    private static bool _inMemory;

    public static IReadOnlyList<Asset> Assets => _assets;

    /// <summary>Raised after anything is added, changed or deleted.</summary>
    public static event EventHandler? Changed;

    /// <summary>Set when the file couldn't be read or saved (shown once on the Overview page).</summary>
    public static string? Problem { get; private set; }

    public static string DefaultFile => Path.Combine(AppSettings.Root, "assets.json");

    public static string DataFile => string.IsNullOrWhiteSpace(App.Settings.DataFile) ? DefaultFile : App.Settings.DataFile!;

    public static void Load()
    {
        _inMemory = false;
        Problem = null;
        _assets = [];
        AssetStatuses.Custom = [];
        string file = DataFile;
        try
        {
            if (File.Exists(file))
            {
                var model = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(file), Json);
                _assets = model?.Assets ?? [];
                AssetStatuses.Custom = model?.CustomStatuses ?? [];
            }
        }
        catch (Exception ex)
        {
            Problem = $"AssetHawk couldn't read {file} ({ex.Message}). Your previous copy is kept as {Path.GetFileName(file)}.bak next to it. Nothing has been overwritten.";
            _inMemory = true; // don't overwrite a file we couldn't read
            try
            {
                string bak = file + ".bak";
                if (File.Exists(bak))
                {
                    var model = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(bak), Json);
                    _assets = model?.Assets ?? [];
                    AssetStatuses.Custom = model?.CustomStatuses ?? [];
                }
            }
            catch { /* nothing more to try */ }
        }
        foreach (var a in _assets) { a.Normalize(); RememberStatus(a.Status); }
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>The self-test and screenshots work on sample assets that are never saved.</summary>
    public static void LoadSampleInMemory()
    {
        _inMemory = true;
        AssetStatuses.Custom = ["Loaner"];
        _assets = SampleAssets.Create();
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Moves the list to another file (Settings). An existing file there is loaded instead of overwritten.</summary>
    public static void UseFile(string? file)
    {
        App.Settings.DataFile = string.IsNullOrWhiteSpace(file) || file == DefaultFile ? null : file;
        App.Settings.Save();
        if (File.Exists(DataFile)) Load();
        else Save();
    }

    public static Asset? Find(string id) => _assets.FirstOrDefault(a => a.Id == id);

    /// <summary>Another asset that already has this serial number, if any.</summary>
    public static Asset? SerialInUse(string serial, string? exceptId) =>
        string.IsNullOrWhiteSpace(serial) ? null
        : _assets.FirstOrDefault(a => a.Id != exceptId && a.Serial.Equals(serial.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Another laptop that already has this asset tag, if any.</summary>
    public static Asset? TagInUse(string tag, string? exceptId) =>
        string.IsNullOrWhiteSpace(tag) ? null
        : _assets.FirstOrDefault(a => a.Id != exceptId && a.AssetTag.Equals(tag.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Adds a new asset or replaces the one with the same id.</summary>
    public static void Save(Asset asset)
    {
        asset.Normalize();
        RememberStatus(asset.Status);
        asset.Updated = DateTime.Now;
        int i = _assets.FindIndex(a => a.Id == asset.Id);
        if (i >= 0) _assets[i] = asset;
        else
        {
            asset.Created = asset.Updated;
            _assets.Add(asset);
        }
        Save();
    }

    public static void AddRange(IEnumerable<Asset> assets)
    {
        foreach (var a in assets)
        {
            a.Normalize();
            RememberStatus(a.Status);
            a.Created = a.Updated = DateTime.Now;
            _assets.Add(a);
        }
        Save();
    }

    /// <summary>A status that isn't built in becomes one of your custom statuses.</summary>
    private static void RememberStatus(string status)
    {
        if (status.Length > 0 && !AssetStatuses.All.Contains(status, StringComparer.OrdinalIgnoreCase)) AssetStatuses.Custom.Add(status);
    }

    /// <summary>Adds a custom status (Settings). Returns an error, or null.</summary>
    public static string? AddStatus(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return "Type a name for the status.";
        if (name.Length > 40) return "Keep status names under 40 characters.";
        if (AssetStatuses.All.Contains(name, StringComparer.OrdinalIgnoreCase)) return $"\u201C{name}\u201D is already a status.";
        AssetStatuses.Custom.Add(name);
        Save();
        return null;
    }

    /// <summary>Renames a custom status everywhere it's used.</summary>
    public static string? RenameStatus(string oldName, string newName)
    {
        newName = newName.Trim();
        if (newName.Length == 0) return "Type a name for the status.";
        if (newName.Length > 40) return "Keep status names under 40 characters.";
        if (!newName.Equals(oldName, StringComparison.OrdinalIgnoreCase) && AssetStatuses.All.Contains(newName, StringComparer.OrdinalIgnoreCase))
            return $"\u201C{newName}\u201D is already a status.";
        int i = AssetStatuses.Custom.FindIndex(c => c.Equals(oldName, StringComparison.OrdinalIgnoreCase));
        if (i < 0) return "Built-in statuses can't be renamed.";
        AssetStatuses.Custom[i] = newName;
        foreach (var a in _assets.Where(a => a.Status.Equals(oldName, StringComparison.OrdinalIgnoreCase))) a.Status = newName;
        Save();
        return null;
    }

    /// <summary>Removes a custom status; assets that had it move to <paramref name="moveTo"/>.</summary>
    public static void RemoveStatus(string name, string moveTo)
    {
        AssetStatuses.Custom.RemoveAll(c => c.Equals(name, StringComparison.OrdinalIgnoreCase));
        foreach (var a in _assets.Where(a => a.Status.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            a.Status = moveTo;
            a.Updated = DateTime.Now;
        }
        Save();
    }

    public static int CountWithStatus(string status) => _assets.Count(a => a.Status.Equals(status, StringComparison.OrdinalIgnoreCase));

    public static void Delete(Asset asset)
    {
        _assets.RemoveAll(a => a.Id == asset.Id);
        Save();
    }

    private static void Save()
    {
        if (!_inMemory)
        {
            string file = DataFile;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(new FileModel { CustomStatuses = AssetStatuses.Custom, Assets = _assets }, Json));
                if (File.Exists(file)) File.Replace(tmp, file, file + ".bak", ignoreMetadataErrors: true);
                else File.Move(tmp, file);
                Problem = null;
            }
            catch (Exception ex)
            {
                Problem = $"AssetHawk couldn't save to {file}: {ex.Message}";
                Toaster.Show("Couldn't save your assets. See Settings for where they're kept.");
            }
        }
        Changed?.Invoke(null, EventArgs.Empty);
    }
}
