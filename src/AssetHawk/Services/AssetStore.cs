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
        public int Version { get; set; } = 1;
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
        string file = DataFile;
        try
        {
            if (File.Exists(file))
            {
                var model = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(file), Json);
                _assets = model?.Assets ?? [];
            }
        }
        catch (Exception ex)
        {
            Problem = $"AssetHawk couldn't read {file} ({ex.Message}). Your previous copy is kept as {Path.GetFileName(file)}.bak next to it. Nothing has been overwritten.";
            _inMemory = true; // don't overwrite a file we couldn't read
            try
            {
                string bak = file + ".bak";
                if (File.Exists(bak)) _assets = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(bak), Json)?.Assets ?? [];
            }
            catch { /* nothing more to try */ }
        }
        foreach (var a in _assets) a.Normalize();
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>The self-test and screenshots work on sample assets that are never saved.</summary>
    public static void LoadSampleInMemory()
    {
        _inMemory = true;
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
            a.Created = a.Updated = DateTime.Now;
            _assets.Add(a);
        }
        Save();
    }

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
                File.WriteAllText(tmp, JsonSerializer.Serialize(new FileModel { Assets = _assets }, Json));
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
