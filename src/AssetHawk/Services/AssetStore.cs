using System.IO;
using System.Text.Json;
using AssetHawk.Models;

namespace AssetHawk.Services;

/// <summary>
/// The asset list, saved as JSON (default %AppData%\AssetHawk\assets.json). Every change is written straight away:
/// to a temporary file first, then swapped in, keeping the previous copy as assets.json.bak.
/// </summary>
public static partial class AssetStore
{
    private sealed class FileModel
    {
        public int Version { get; set; } = 2;
        /// <summary>Your own statuses (besides the built-in ones), in the order they were added.</summary>
        public List<string> CustomStatuses { get; set; } = [];
        /// <summary>Set when recovery keys are protected by a master password (null: DPAPI for the Windows account).</summary>
        public VaultInfo? Vault { get; set; }
        /// <summary>AssetHawk Server bookkeeping (what still has to be sent, how far this PC has caught up).</summary>
        public SyncState? Sync { get; set; }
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
        _sync = new();
        AssetStatuses.Custom = [];
        KeyProtector.SetVault(null);
        string file = DataFile;
        try
        {
            if (File.Exists(file))
            {
                var model = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(file), Json);
                _assets = model?.Assets ?? [];
                AssetStatuses.Custom = model?.CustomStatuses ?? [];
                KeyProtector.SetVault(model?.Vault);
                _sync = model?.Sync ?? new();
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
                    KeyProtector.SetVault(model?.Vault);
                }
            }
            catch { /* nothing more to try */ }
        }
        foreach (var a in _assets) { a.Normalize(); RememberStatus(a.Status); }
        // "Remember on this PC"
        if (KeyProtector.Vault is { } vault && vault.Salt == App.Settings.VaultSalt && KeyProtector.UnlockWithKey(KeyProtector.RecallKey(App.Settings.VaultKey)))
            ReopenAll(save: !_inMemory);
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>The self-test and screenshots work on sample assets that are never saved.</summary>
    public static void LoadSampleInMemory()
    {
        _inMemory = true;
        _sync = new();
        KeyProtector.SetVault(null);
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
        Mark(asset.Id);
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
            Mark(a.Id);
        }
        Save();
    }

    /// <summary>A status that isn't built in becomes one of your custom statuses.</summary>
    private static void RememberStatus(string status)
    {
        if (status.Length > 0 && !AssetStatuses.All.Contains(status, StringComparer.OrdinalIgnoreCase))
        {
            AssetStatuses.Custom.Add(status);
            MarkStatuses();
        }
    }

    /// <summary>Adds a custom status (Settings). Returns an error, or null.</summary>
    public static string? AddStatus(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return "Type a name for the status.";
        if (name.Length > 40) return "Keep status names under 40 characters.";
        if (AssetStatuses.All.Contains(name, StringComparer.OrdinalIgnoreCase)) return $"\u201C{name}\u201D is already a status.";
        AssetStatuses.Custom.Add(name);
        MarkStatuses();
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
        foreach (var a in _assets.Where(a => a.Status.Equals(oldName, StringComparison.OrdinalIgnoreCase))) { a.Status = newName; a.Updated = DateTime.Now; Mark(a.Id); }
        MarkStatuses();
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
            Mark(a.Id);
        }
        MarkStatuses();
        Save();
    }

    // ----- Master password for recovery keys -----

    /// <summary>Keys that can't be read with what's unlocked now (another Windows account's DPAPI keys, or locked).</summary>
    public static int UnreadableKeys => _assets.Count(a => a.RecoveryKeyUnreadable);

    private static void ReopenAll(bool save)
    {
        bool changed = false;
        foreach (var a in _assets) if (a.Reopen()) { changed = true; Mark(a.Id); }
        if (changed && save) Save();
    }

    private static void Remember(bool remember)
    {
        if (remember && KeyProtector.CurrentKey is { } key && KeyProtector.Vault is { } vault)
        {
            App.Settings.VaultSalt = vault.Salt;
            App.Settings.VaultKey = KeyProtector.RememberKey(key);
        }
        else
        {
            App.Settings.VaultSalt = App.Settings.VaultKey = null;
        }
        App.Settings.Save();
    }

    public static bool IsRemembered => KeyProtector.Vault is { } v && v.Salt == App.Settings.VaultSalt && App.Settings.VaultKey != null;

    /// <summary>Turns on the master password: every readable key is encrypted with it.</summary>
    public static void SetMasterPassword(string password, bool remember)
    {
        foreach (var a in _assets) a.RecoveryKeyProtected.ToString(); // make sure every key has its current blob
        KeyProtector.CreateVault(password);
        foreach (var a in _assets) { a.Reprotect(); if (a.HasRecoveryKey) Mark(a.Id); }
        MarkVault();
        Remember(remember);
        Save();
    }

    /// <summary>Checks the password and reads the keys. False when it's wrong.</summary>
    public static bool Unlock(string password, bool remember)
    {
        if (!KeyProtector.Unlock(password)) return false;
        Unlocked(remember);
        return true;
    }

    /// <summary>After <see cref="KeyProtector.Unlock"/> succeeded: read the keys (and remember the key if asked).</summary>
    public static void Unlocked(bool remember)
    {
        Remember(remember);
        ReopenAll(save: true);
        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static void Lock()
    {
        foreach (var a in _assets) a.RecoveryKeyProtected.ToString(); // seal any key typed this session first
        KeyProtector.Lock();
        foreach (var a in _assets) a.Relock();
        Remember(false);
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>New master password (must be unlocked): every key is encrypted again with it.</summary>
    public static void ChangeMasterPassword(string password, bool remember)
    {
        if (KeyProtector.IsLocked) throw new InvalidOperationException("Unlock the recovery keys first.");
        KeyProtector.CreateVault(password);
        foreach (var a in _assets) { a.Reprotect(); if (a.HasRecoveryKey) Mark(a.Id); }
        MarkVault();
        Remember(remember);
        Save();
    }

    /// <summary>Back to keys encrypted for this Windows account (must be unlocked).</summary>
    public static void RemoveMasterPassword()
    {
        if (KeyProtector.IsLocked) throw new InvalidOperationException("Unlock the recovery keys first.");
        if (Tracking) throw new InvalidOperationException("Disconnect from AssetHawk Server first: recovery keys on a server always need the master password.");
        KeyProtector.RemoveVault();
        foreach (var a in _assets) a.Reprotect();
        Remember(false);
        Save();
    }

    public static int CountWithStatus(string status) => _assets.Count(a => a.Status.Equals(status, StringComparison.OrdinalIgnoreCase));

    public static void Delete(Asset asset)
    {
        var existing = Find(asset.Id) ?? asset;
        _assets.RemoveAll(a => a.Id == asset.Id);
        MarkDeleted(existing);
        Save();
    }

    /// <summary>Writes the list to disk (and lets the open pages and the sync service know).</summary>
    internal static void Save()
    {
        if (!_inMemory)
        {
            string file = DataFile;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(new FileModel { CustomStatuses = AssetStatuses.Custom, Vault = KeyProtector.Vault, Sync = Tracking || _sync.Cursor > 0 ? _sync : null, Assets = _assets }, Json));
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
