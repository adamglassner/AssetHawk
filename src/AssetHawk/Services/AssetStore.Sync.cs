using System.IO;
using System.Text.Json;
using AssetHawk.Models;
using AssetHawk.Sync;

namespace AssetHawk.Services;

/// <summary>What still has to go to AssetHawk Server, and how far this PC has caught up. Saved in assets.json.</summary>
public sealed class SyncState
{
    public long Cursor { get; set; }
    public List<string> Pending { get; set; } = [];
    /// <summary>Deleted assets still to tell the server about (id → the revision this PC last saw).</summary>
    public Dictionary<string, long> Deletes { get; set; } = [];
    public bool Statuses { get; set; }
    public bool Vault { get; set; }
    public long StatusesRev { get; set; }
    public long VaultRev { get; set; }

    public bool HasChanges => Pending.Count > 0 || Deletes.Count > 0 || Statuses || Vault;
}

public static partial class AssetStore
{
    private static SyncState _sync = new();
    private static bool _applying;
    private static readonly HashSet<string> _markedDuringSync = [];
    private static bool _sending;

    /// <summary>True while this PC is signed in to AssetHawk Server, so changes are noted for sending.</summary>
    public static bool Tracking => !string.IsNullOrEmpty(App.Settings.ServerToken);

    public static SyncState SyncInfo => _sync;

    private static void Mark(string id)
    {
        if (!Tracking || _applying) return;
        if (!_sync.Pending.Contains(id)) _sync.Pending.Add(id);
        if (_sending) _markedDuringSync.Add(id);
    }

    private static void MarkStatuses()
    {
        if (!Tracking || _applying) return;
        _sync.Statuses = true;
        if (_sending) _markedDuringSync.Add("\u0001statuses");
    }

    private static void MarkVault()
    {
        if (!Tracking || _applying) return;
        _sync.Vault = true;
        if (_sending) _markedDuringSync.Add("\u0001vault");
    }

    private static void MarkDeleted(Asset a)
    {
        if (!Tracking || _applying) return;
        _sync.Pending.Remove(a.Id);
        if (a.ServerRev > 0) _sync.Deletes[a.Id] = a.ServerRev;
        if (_sending) _markedDuringSync.Add(a.Id);
    }

    /// <summary>An asset as it goes to the server: its JSON, with the recovery key only when it's sealed with the master
    /// password (a key encrypted for one Windows account stays on that PC).</summary>
    public static string AssetData(Asset a)
    {
        var copy = a.Clone();
        copy.ServerRev = 0;
        string blob = copy.RecoveryKeyProtected; // throws when a new key would need the locked master password
        if (blob.Length > 0 && !KeyProtector.IsMasterBlob(blob)) copy.RecoveryKeyProtected = "";
        return JsonSerializer.Serialize(copy);
    }

    /// <summary>The changes to send now. Call <see cref="ApplyServer"/> with the answer.</summary>
    public static List<SyncRecord> BuildChanges()
    {
        _markedDuringSync.Clear();
        _sending = true;
        var list = new List<SyncRecord>();
        if (_sync.Vault)
        {
            list.Add(KeyProtector.Vault is { } v
                ? new SyncRecord(Protocol.KindVault, Protocol.VaultId, 0, _sync.VaultRev, false, DateTime.UtcNow, JsonSerializer.Serialize(v))
                : new SyncRecord(Protocol.KindVault, Protocol.VaultId, 0, _sync.VaultRev, true, DateTime.UtcNow, null));
        }
        if (_sync.Statuses)
            list.Add(new SyncRecord(Protocol.KindSettings, Protocol.StatusesId, 0, _sync.StatusesRev, false, DateTime.UtcNow, JsonSerializer.Serialize(AssetStatuses.Custom)));
        foreach (var id in _sync.Pending.ToList())
        {
            if (Find(id) is not { } a) { _sync.Pending.Remove(id); continue; }
            try { list.Add(new SyncRecord(Protocol.KindAsset, a.Id, 0, a.ServerRev, false, a.Updated.ToUniversalTime(), AssetData(a))); }
            catch (InvalidOperationException) { /* key needs unlocking: try again later */ }
        }
        foreach (var (id, rev) in _sync.Deletes)
            list.Add(new SyncRecord(Protocol.KindAsset, id, 0, rev, true, DateTime.UtcNow, null));
        return list;
    }

    /// <summary>Called when a sync request failed: nothing was applied.</summary>
    public static void SyncFailed() => _sending = false;

    /// <summary>
    /// Applies the server's answer: what everyone else changed (and the server's copy of what this PC sent), then clears
    /// what got through. Returns how many of this PC's changes were turned down because someone saved first.
    /// </summary>
    public static int ApplyServer(List<SyncRecord> sent, SyncResponse response)
    {
        _sending = false;
        int turnedDown = 0;
        _applying = true;
        try
        {
            ApplyRecords(response.Records);

            // What got through (or was turned down: the server's version just arrived) is done, unless it changed again meanwhile.
            var conflicts = new HashSet<string>(response.Conflicts);
            foreach (var ch in sent)
            {
                string key = ch.Kind == Protocol.KindAsset ? ch.Id : "\u0001" + (ch.Kind == Protocol.KindVault ? "vault" : "statuses");
                if (_markedDuringSync.Contains(key)) continue;
                if (conflicts.Contains(ch.Id)) turnedDown++;
                if (ch.Kind == Protocol.KindVault) _sync.Vault = false;
                else if (ch.Kind == Protocol.KindSettings) _sync.Statuses = false;
                else if (ch.Deleted) _sync.Deletes.Remove(ch.Id);
                else _sync.Pending.Remove(ch.Id);
            }
            _sync.Cursor = response.Cursor;
        }
        finally { _applying = false; }
        Save();
        return turnedDown;
    }

    private static void ApplyRecords(IEnumerable<SyncRecord> records)
    {
        foreach (var r in records)
        {
            switch (r.Kind)
            {
                case Protocol.KindVault:
                    _sync.VaultRev = r.Rev;
                    var vault = r.Deleted || r.Data == null ? null : JsonSerializer.Deserialize<VaultInfo>(r.Data);
                    var current = KeyProtector.Vault;
                    bool same = vault != null && current != null && vault.Salt == current.Salt && vault.Check == current.Check;
                    if (!same && !(vault == null && current == null))
                    {
                        // A new master password (another admin set or changed it): keys stay locked until it's entered here.
                        foreach (var a in _assets) a.RecoveryKeyProtected.ToString();
                        KeyProtector.SetVault(vault);
                        if (vault != null && vault.Salt == App.Settings.VaultSalt) KeyProtector.UnlockWithKey(KeyProtector.RecallKey(App.Settings.VaultKey));
                        foreach (var a in _assets) { a.Relock(); a.Reopen(); }
                    }
                    break;
                case Protocol.KindSettings when r.Id == Protocol.StatusesId:
                    _sync.StatusesRev = r.Rev;
                    if (!r.Deleted && r.Data != null) AssetStatuses.Custom = JsonSerializer.Deserialize<List<string>>(r.Data) ?? [];
                    break;
                case Protocol.KindAsset:
                    int i = _assets.FindIndex(a => a.Id == r.Id);
                    if (r.Deleted || r.Data == null)
                    {
                        if (i >= 0) _assets.RemoveAt(i);
                        _sync.Pending.Remove(r.Id);
                        break;
                    }
                    var incoming = JsonSerializer.Deserialize<Asset>(r.Data);
                    if (incoming == null) break;
                    incoming.Id = r.Id;
                    incoming.ServerRev = r.Rev;
                    // A key this PC keeps for its own Windows account (never sent) stays here.
                    if (i >= 0 && !incoming.HasRecoveryKey && KeyProtector.IsDpapiBlob(_assets[i].RecoveryKeyProtected))
                        incoming.RecoveryKeyProtected = _assets[i].RecoveryKeyProtected;
                    incoming.Normalize();
                    RememberStatus(incoming.Status);
                    if (i >= 0) _assets[i] = incoming; else _assets.Add(incoming);
                    break;
            }
        }
    }

    // ----- Connecting -----

    /// <summary>First connection to an empty server: everything on this PC goes up.</summary>
    public static void StartUpload(long cursor)
    {
        _sync = new SyncState
        {
            Cursor = cursor,
            Pending = _assets.Select(a => a.Id).ToList(),
            Statuses = true,
            Vault = KeyProtector.HasMasterPassword,
        };
        foreach (var a in _assets) a.ServerRev = 0;
        Save();
    }

    /// <summary>Use the server's list: this PC's list is copied to a backup file next to it, then replaced.</summary>
    public static string AdoptServer(SyncResponse everything)
    {
        string backup = "";
        try
        {
            if (File.Exists(DataFile))
            {
                backup = Path.Combine(Path.GetDirectoryName(DataFile)!, $"assets before server {DateTime.Now:yyyy-MM-dd HHmm}.json");
                File.Copy(DataFile, backup, overwrite: true);
            }
        }
        catch { backup = ""; }
        _applying = true;
        try
        {
            _assets = [];
            AssetStatuses.Custom = [];
            KeyProtector.SetVault(null);
            _sync = new SyncState();
            ApplyRecords(everything.Records);
            _sync.Cursor = everything.Cursor;
        }
        finally { _applying = false; }
        Save();
        return backup;
    }

    /// <summary>
    /// Add this PC's assets to the server's list. <paramref name="localKeys"/> are this PC's readable recovery keys (by asset
    /// id), read before the server's master password was put in place; they're sealed again with it. Assets whose serial
    /// is already on the server are left out (the server's copy wins). Returns how many were added.
    /// </summary>
    public static int MergeIntoServer(SyncResponse everything, Dictionary<string, string> localKeys)
    {
        var mine = _assets.ToList();
        var myStatuses = AssetStatuses.Custom.ToList();
        bool serverHasVault = everything.Records.Any(r => r.Kind == Protocol.KindVault && !r.Deleted);
        _applying = true;
        try
        {
            _assets = [];
            AssetStatuses.Custom = [];
            _sync = new SyncState();
            // The server's master password arrives with the records (the caller has already put it in place and unlocked
            // it when this PC's keys have to be sealed with it).
            ApplyRecords(everything.Records);
            _sync.Cursor = everything.Cursor;
            foreach (var st in myStatuses) if (!AssetStatuses.All.Contains(st, StringComparer.OrdinalIgnoreCase)) AssetStatuses.Custom.Add(st);
        }
        finally { _applying = false; }

        int added = 0;
        foreach (var a in mine)
        {
            if (a.Serial.Length > 0 && SerialInUse(a.Serial, null) != null) continue;
            if (Find(a.Id) != null) continue;
            a.ServerRev = 0;
            if (localKeys.TryGetValue(a.Id, out var key)) a.RecoveryKey = key; // sealed again with the master password now in use
            else if (a.HasRecoveryKey && !KeyProtector.IsDpapiBlob(a.RecoveryKeyProtected)) a.RecoveryKey = ""; // locked with a password that's gone
            _assets.Add(a);
            Mark(a.Id);
            added++;
        }
        MarkStatuses();
        if (!serverHasVault && KeyProtector.HasMasterPassword) MarkVault();
        Save();
        return added;
    }

    /// <summary>Signed out: forget the server bookkeeping (the list itself stays).</summary>
    public static void StopTracking()
    {
        _sync = new SyncState();
        foreach (var a in _assets) a.ServerRev = 0;
        Save();
    }

    /// <summary>For the merge: the plain recovery keys this PC can read now.</summary>
    public static Dictionary<string, string> ReadableKeys() =>
        _assets.Where(a => a.RecoveryKey.Length > 0).ToDictionary(a => a.Id, a => a.RecoveryKey);
}
