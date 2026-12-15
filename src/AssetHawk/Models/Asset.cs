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

    public DateTime Created { get; set; } = DateTime.Now;
    public DateTime Updated { get; set; } = DateTime.Now;

    public bool IsLaptop => AssetTypes.IsLaptop(Type);

    /// <summary>"Maya Chen", or "" when nobody is assigned.</summary>
    public string FullName => $"{FirstName} {LastName}".Trim();

    public bool IsAssigned => FullName.Length > 0 || Email.Length > 0;

    /// <summary>"Maya Chen", the email, or "Unassigned".</summary>
    public string AssignedTo => FullName.Length > 0 ? FullName : Email.Length > 0 ? Email : "Unassigned";

    /// <summary>"Dell Latitude 7440", or the type when neither is filled in.</summary>
    public string Title
    {
        get
        {
            string t = $"{Manufacturer} {Model}".Trim();
            return t.Length > 0 ? t : Type;
        }
    }

    /// <summary>The key people are grouped by on the People page: email, else name, else "".</summary>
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
    }

    public Asset Clone() => (Asset)MemberwiseClone();

    /// <summary>True when the search text matches any field.</summary>
    public bool Matches(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        foreach (var word in query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            bool hit = new[] { FirstName, LastName, Email, Type, Manufacturer, Model, Serial, Ram, Cpu, Graphics, Ssd, AssetTag }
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
