using System.Text.Json.Serialization;
using AssetHawk.Services;

namespace AssetHawk.Models;

/// <summary>One tracked device. The laptop fields (RAM, CPU, graphics, SSD, asset tag) are only kept for laptops.</summary>
public sealed class Asset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    // Who has it
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";

    // What it is
    public string Type { get; set; } = AssetTypes.Laptop;
    public string Manufacturer { get; set; } = "";
    public string Model { get; set; } = "";
    public string Serial { get; set; } = "";

    // Laptop details
    public string Ram { get; set; } = "";
    public string Cpu { get; set; } = "";
    public string Graphics { get; set; } = "";
    public string Ssd { get; set; } = "";
    public string AssetTag { get; set; } = "";

    // Status (every asset)
    public string Status { get; set; } = "";

    // Disk encryption (laptops and desktops)
    /// <summary>"", "BitLocker", "FileVault" or "Other".</summary>
    public string Encryption { get; set; } = "";
    /// <summary>BitLocker's recovery key ID (the first group of the key's identifier), to find the right key.</summary>
    public string RecoveryKeyId { get; set; } = "";

    private string _recoveryKey = "";
    private string? _recoveryKeyBlob;
    private bool _recoveryKeyReadable = true;

    /// <summary>The BitLocker or FileVault recovery key in plain text. Never written to disk as is: see <see cref="RecoveryKeyProtected"/>.</summary>
    [JsonIgnore]
    public string RecoveryKey
    {
        get => _recoveryKey;
        set { _recoveryKey = value ?? ""; _recoveryKeyBlob = null; _recoveryKeyReadable = true; }
    }

    /// <summary>
    /// What's saved in assets.json: the recovery key encrypted for this Windows account (DPAPI). A key saved by another
    /// Windows account or PC can't be read here; it's kept as is (and shown as unreadable) until someone replaces it.
    /// </summary>
    [JsonPropertyName("RecoveryKeyProtected")]
    public string RecoveryKeyProtected
    {
        get => _recoveryKeyBlob ??= _recoveryKey.Length == 0 ? "" : KeyProtector.Protect(_recoveryKey);
        set
        {
            _recoveryKeyBlob = value ?? "";
            var (ok, plain) = KeyProtector.TryUnprotect(_recoveryKeyBlob);
            _recoveryKey = plain;
            _recoveryKeyReadable = ok;
        }
    }

    /// <summary>True when a key is saved but this Windows account can't decrypt it.</summary>
    [JsonIgnore]
    public bool RecoveryKeyUnreadable => !_recoveryKeyReadable;

    [JsonIgnore]
    public bool HasRecoveryKey => _recoveryKey.Length > 0 || !_recoveryKeyReadable;

    /// <summary>True when the key is protected by the master password and that hasn't been entered yet.</summary>
    [JsonIgnore]
    public bool RecoveryKeyLocked => !_recoveryKeyReadable && KeyProtector.IsLocked && KeyProtector.IsMasterBlob(_recoveryKeyBlob);

    /// <summary>Encrypt the key again the current way on the next save (after the master password is set, changed or removed).</summary>
    internal void Reprotect()
    {
        if (_recoveryKeyReadable) _recoveryKeyBlob = null;
    }

    /// <summary>After unlocking: read a key that couldn't be read before. A readable key that still uses DPAPI moves to the master password.</summary>
    internal bool Reopen()
    {
        if (!_recoveryKeyReadable && !string.IsNullOrEmpty(_recoveryKeyBlob))
        {
            var (ok, plain) = KeyProtector.TryUnprotect(_recoveryKeyBlob);
            if (ok) { _recoveryKey = plain; _recoveryKeyReadable = true; }
        }
        if (_recoveryKeyReadable && KeyProtector.HasMasterPassword && KeyProtector.IsDpapiBlob(_recoveryKeyBlob))
        {
            _recoveryKeyBlob = null;
            return true; // changed: needs saving
        }
        return false;
    }

    /// <summary>After locking: forget the plain key of master-password keys.</summary>
    internal void Relock()
    {
        if (_recoveryKeyReadable && _recoveryKey.Length > 0 && KeyProtector.IsMasterBlob(_recoveryKeyBlob))
        {
            _recoveryKey = "";
            _recoveryKeyReadable = false;
        }
    }

    /// <summary>AssetHawk Server: the server's revision of this asset when this PC last synced it (0 = never synced).</summary>
    public long ServerRev { get; set; }

    public DateTime Created { get; set; } = DateTime.Now;
    public DateTime Updated { get; set; } = DateTime.Now;

    [JsonIgnore] public bool IsLaptop => AssetTypes.IsLaptop(Type);

    /// <summary>Laptops and desktops can have BitLocker or FileVault recovery keys.</summary>
    [JsonIgnore] public bool CanHaveEncryption => AssetTypes.HasEncryption(Type);

    /// <summary>"Maya Chen", or "" when nobody is assigned.</summary>
    [JsonIgnore]
    public string FullName => $"{FirstName} {LastName}".Trim();

    [JsonIgnore]
    public bool IsAssigned => FullName.Length > 0 || Email.Length > 0;

    /// <summary>"Maya Chen", the email, or "Unassigned".</summary>
    [JsonIgnore]
    public string AssignedTo => FullName.Length > 0 ? FullName : Email.Length > 0 ? Email : "Unassigned";

    /// <summary>"Dell Latitude 7440", or the type when neither is filled in.</summary>
    [JsonIgnore]
    public string Title
    {
        get
        {
            string t = $"{Manufacturer} {Model}".Trim();
            return t.Length > 0 ? t : Type;
        }
    }

    /// <summary>The key people are grouped by on the People page: email, else name, else "".</summary>
    [JsonIgnore]
    public string PersonKey => Email.Length > 0 ? Email.Trim().ToLowerInvariant() : FullName.ToLowerInvariant();

    /// <summary>Blanks the laptop-only fields when the asset isn't a laptop.</summary>
    public void Normalize()
    {
        FirstName = FirstName.Trim();
        LastName = LastName.Trim();
        Email = Email.Trim();
        Type = AssetTypes.Canonical(Type);
        Manufacturer = Manufacturer.Trim();
        Model = Model.Trim();
        Serial = Serial.Trim();
        if (IsLaptop)
        {
            Ram = Ram.Trim();
            Cpu = Cpu.Trim();
            Graphics = Graphics.Trim();
            Ssd = Ssd.Trim();
            AssetTag = AssetTag.Trim();
        }
        else
        {
            Ram = Cpu = Graphics = Ssd = AssetTag = "";
        }
        Status = Status.Trim().Length == 0 ? (IsAssigned ? AssetStatuses.InUse : AssetStatuses.InStock) : AssetStatuses.Canonical(Status);
        if (CanHaveEncryption)
        {
            Encryption = Encryption.Trim();
            RecoveryKeyId = RecoveryKeyId.Trim();
            if (!RecoveryKeyUnreadable && _recoveryKey != _recoveryKey.Trim()) RecoveryKey = _recoveryKey.Trim();
        }
        else
        {
            Encryption = RecoveryKeyId = "";
            if (HasRecoveryKey) RecoveryKey = "";
        }
    }

    public Asset Clone() => (Asset)MemberwiseClone();

    /// <summary>True when the search text matches any field.</summary>
    public bool Matches(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        foreach (var word in query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            bool hit = new[] { FirstName, LastName, Email, Type, Manufacturer, Model, Serial, Ram, Cpu, Graphics, Ssd, AssetTag, Status, Encryption, RecoveryKeyId }
                .Any(f => f.Contains(word, StringComparison.OrdinalIgnoreCase));
            if (!hit) return false;
        }
        return true;
    }
}

/// <summary>The kinds of asset, with their icons.</summary>
public static class AssetTypes
{
    public const string Laptop = "Laptop";
    public const string Desktop = "Desktop";
    public const string Monitor = "Monitor";
    public const string Phone = "Phone";
    public const string Tablet = "Tablet";
    public const string Printer = "Printer";
    public const string Network = "Network device";
    public const string Server = "Server";
    public const string Accessory = "Accessory";
    public const string Other = "Other";

    public static readonly string[] All = [Laptop, Desktop, Monitor, Phone, Tablet, Printer, Network, Server, Accessory, Other];

    public static bool IsLaptop(string? type) => string.Equals(type?.Trim(), Laptop, StringComparison.OrdinalIgnoreCase);

    public static bool HasEncryption(string? type) => IsLaptop(type) || string.Equals(type?.Trim(), Desktop, StringComparison.OrdinalIgnoreCase);

    /// <summary>Matches a typed or imported type to one of <see cref="All"/> ("notebook" is a laptop, "pc" a desktop…). Unknown types stay as typed.</summary>
    public static string Canonical(string? type)
    {
        string t = (type ?? "").Trim();
        if (t.Length == 0) return Other;
        foreach (var known in All)
            if (known.Equals(t, StringComparison.OrdinalIgnoreCase)) return known;
        string l = t.ToLowerInvariant();
        if (l is "notebook" or "laptops" or "ultrabook" or "chromebook") return Laptop;
        if (l is "pc" or "workstation" or "computer" or "desktops" or "tower") return Desktop;
        if (l is "display" or "screen" or "monitors") return Monitor;
        if (l is "mobile" or "cell phone" or "cellphone" or "smartphone" or "phones" or "iphone") return Phone;
        if (l is "ipad" or "tablets") return Tablet;
        if (l is "printers" or "scanner" or "copier") return Printer;
        if (l is "network" or "router" or "switch" or "firewall" or "access point" or "ap") return Network;
        if (l is "servers" or "nas") return Server;
        if (l is "dock" or "docking station" or "keyboard" or "mouse" or "headset" or "peripheral" or "accessories") return Accessory;
        return t;
    }

    public static string Glyph(string? type) => Canonical(type) switch
    {
        Laptop => Ic.Laptop,
        Desktop => Ic.Desktop,
        Monitor => Ic.WindowNew,
        Phone => Ic.Phone,
        Tablet => Ic.Devices,
        Printer => Ic.Print,
        Network => Ic.PlugConnected,
        Server => Ic.Server,
        Accessory => Ic.Keyboard,
        _ => Ic.Tag,
    };
}

/// <summary>Where an asset is in its life. Built-in statuses plus your own (saved with the asset list).</summary>
public static class AssetStatuses
{
    public const string InUse = "In use";
    public const string Deployed = "Deployed";
    public const string InStock = "In stock";
    public const string OnHold = "On hold";
    public const string InRepair = "In repair";
    public const string Retired = "Retired";
    public const string Lost = "Lost or stolen";

    public static readonly string[] BuiltIn = [InUse, Deployed, InStock, OnHold, InRepair, Retired, Lost];

    /// <summary>Statuses you added (Settings, or "Custom…" in the editor). Kept by AssetStore.</summary>
    public static List<string> Custom { get; set; } = [];

    /// <summary>Built-in first, then custom ones in the order they were added.</summary>
    public static IEnumerable<string> All => BuiltIn.Concat(Custom.Where(c => !BuiltIn.Contains(c, StringComparer.OrdinalIgnoreCase)));

    public static bool IsBuiltIn(string status) => BuiltIn.Contains(status, StringComparer.OrdinalIgnoreCase);

    /// <summary>Matches typed or imported text to a known status ("active" is In use, "spare" In stock…). Unknown text stays as typed.</summary>
    public static string Canonical(string? status)
    {
        string t = (status ?? "").Trim();
        if (t.Length == 0) return "";
        foreach (var known in All)
            if (known.Equals(t, StringComparison.OrdinalIgnoreCase)) return known;
        string l = t.ToLowerInvariant();
        if (l is "inuse" or "in-use" or "active" or "assigned" or "using") return InUse;
        if (l is "issued" or "checked out" or "checkedout" or "out") return Deployed;
        if (l is "instock" or "stock" or "spare" or "available" or "ready" or "in storage" or "storage" or "unassigned") return InStock;
        if (l is "hold" or "onhold" or "pending" or "reserved" or "quarantine") return OnHold;
        if (l is "repair" or "inrepair" or "broken" or "rma" or "out for repair" or "maintenance") return InRepair;
        if (l is "retire" or "decommissioned" or "disposed" or "recycled" or "eol" or "end of life") return Retired;
        if (l is "lost" or "stolen" or "missing" or "lost/stolen") return Lost;
        return t;
    }

    /// <summary>(text brush, background brush) for the status badge.</summary>
    public static (string Fg, string Bg) Colors(string status) => Canonical(status) switch
    {
        InUse or Deployed => ("Brush.Positive", "Brush.PositiveSoft"),
        InStock => ("Brush.Accent", "Brush.AccentSoft"),
        OnHold or InRepair => ("Brush.Warn", "Brush.WarnSoft"),
        Lost => ("Brush.Danger", "Brush.DangerSoft"),
        Retired => ("Brush.TextMuted", "Brush.SurfaceAlt"),
        _ => ("Brush.Code", "Brush.SurfaceAlt"),
    };

    /// <summary>Statuses that count as "out of service" (not in the active totals on Overview).</summary>
    public static bool IsInactive(string status) => Canonical(status) is Retired or Lost;
}

/// <summary>Disk encryption choices and the shape of their recovery keys.</summary>
public static class Encryptions
{
    public const string BitLocker = "BitLocker";
    public const string FileVault = "FileVault";
    public const string Other = "Other";

    public static readonly string[] All = [BitLocker, FileVault, Other];

    public static string Canonical(string? value)
    {
        string t = (value ?? "").Trim();
        if (t.Length == 0) return "";
        string l = t.ToLowerInvariant().Replace(" ", "");
        if (l is "bitlocker" or "bde" or "windows") return BitLocker;
        if (l is "filevault" or "filevault2" or "fv" or "fv2" or "mac" or "macos") return FileVault;
        if (l is "none" or "no" or "off" or "notset") return "";
        return Other;
    }

    /// <summary>
    /// Checks and tidies a recovery key. BitLocker keys are 48 digits in 8 groups of 6; FileVault personal recovery
    /// keys are 24 letters and digits in 6 groups of 4. Returns the tidy key, or an error.
    /// </summary>
    public static (string Key, string? Error) Tidy(string encryption, string key)
    {
        key = key.Trim();
        if (key.Length == 0) return ("", null);
        if (encryption == BitLocker)
        {
            string digits = new(key.Where(char.IsDigit).ToArray());
            if (digits.Length != 48 || key.Any(c => char.IsLetter(c)))
                return (key, "A BitLocker recovery key is 48 digits (8 groups of 6), like 123456-123456-… Check for a missing group.");
            return (string.Join("-", Enumerable.Range(0, 8).Select(i => digits.Substring(i * 6, 6))), null);
        }
        if (encryption == FileVault)
        {
            string chars = new(key.Where(char.IsLetterOrDigit).ToArray());
            // Personal recovery keys: 24 characters. Institutional keys are different, so anything else is kept as typed.
            if (chars.Length == 24) return (string.Join("-", Enumerable.Range(0, 6).Select(i => chars.Substring(i * 4, 4))).ToUpperInvariant(), null);
        }
        return (key, null);
    }
}
