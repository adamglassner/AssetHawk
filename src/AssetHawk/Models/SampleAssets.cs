namespace AssetHawk.Models;

/// <summary>Made-up assets for the self-test and screenshots. Never saved, never shown to people using the app.</summary>
public static class SampleAssets
{
    public static List<Asset> Create()
    {
        var now = DateTime.Now;
        int n = 0;
        Asset L(string first, string last, string mfr, string model, string serial, string ram, string cpu, string gpu, string ssd, string tag) => new()
        {
            Id = $"sample-{++n}", FirstName = first, LastName = last,
            Email = first.Length == 0 ? "" : $"{first.ToLowerInvariant()}.{last.ToLowerInvariant()}@example.com",
            Type = AssetTypes.Laptop, Manufacturer = mfr, Model = model, Serial = serial,
            Ram = ram, Cpu = cpu, Graphics = gpu, Ssd = ssd, AssetTag = tag,
            Created = now.AddDays(-40 + n), Updated = now.AddDays(-20 + n),
        };
        Asset D(string first, string last, string type, string mfr, string model, string serial) => new()
        {
            Id = $"sample-{++n}", FirstName = first, LastName = last,
            Email = first.Length == 0 ? "" : $"{first.ToLowerInvariant()}.{last.ToLowerInvariant()}@example.com",
            Type = type, Manufacturer = mfr, Model = model, Serial = serial,
            Created = now.AddDays(-40 + n), Updated = now.AddDays(-20 + n),
        };

        return
        [
            L("Maya", "Chen", "Dell", "Latitude 7440", "7HX2KQ3", "16 GB", "Intel Core i7-1365U", "Intel Iris Xe", "512 GB", "AH-0001"),
            L("Sam", "Ellis", "Lenovo", "ThinkPad T14 Gen 4", "PF4M2ZQ1", "32 GB", "AMD Ryzen 7 PRO 7840U", "AMD Radeon 780M", "1 TB", "AH-0002"),
            L("Nina", "Alvarez", "Apple", "MacBook Pro 14\" (M3)", "C02ZK1XYMD6R", "18 GB", "Apple M3 Pro", "Apple M3 Pro 14-core GPU", "512 GB", "AH-0003"),
            L("Theo", "Brooks", "HP", "EliteBook 840 G10", "5CG3381KQ2", "16 GB", "Intel Core i5-1345U", "Intel Iris Xe", "256 GB", "AH-0004"),
            L("Priya", "Shah", "Dell", "Precision 5570", "9JQ7KM3", "64 GB", "Intel Core i9-12900H", "NVIDIA RTX A2000 8GB", "2 TB", "AH-0005"),
            L("", "", "Lenovo", "ThinkPad E16", "PF5A9XC2", "16 GB", "Intel Core i5-1335U", "Intel Iris Xe", "512 GB", "AH-0006"),
            D("Maya", "Chen", AssetTypes.Monitor, "Dell", "U2723QE", "CN0K2X1F"),
            D("Maya", "Chen", AssetTypes.Phone, "Apple", "iPhone 15", "F2LZK8QWN7"),
            D("Sam", "Ellis", AssetTypes.Desktop, "Dell", "OptiPlex 7010", "4TQ8BW3"),
            D("Sam", "Ellis", AssetTypes.Accessory, "Lenovo", "ThinkPad Universal USB-C Dock", "ZK1A2B3C"),
            D("Nina", "Alvarez", AssetTypes.Tablet, "Apple", "iPad Air (M2)", "H7QXL2M9PD"),
            D("Theo", "Brooks", AssetTypes.Phone, "Samsung", "Galaxy S24", "R5CX21ABC9D"),
            D("", "", AssetTypes.Printer, "Brother", "HL-L8360CDW", "U64180K2N123456"),
            D("", "", AssetTypes.Network, "Ubiquiti", "UniFi Switch Pro 24", "F4E2C1A9B7D3"),
            D("", "", AssetTypes.Server, "Synology", "DS923+", "2240QZR1234"),
        ];
    }
}
