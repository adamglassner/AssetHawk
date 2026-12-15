using System.ComponentModel;

namespace AssetHawk.Models;

/// <summary>One section of the app. Drives the sidebar.</summary>
public sealed class ModuleInfo : INotifyPropertyChanged
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    /// <summary>Icon glyph from <see cref="Ic"/>.</summary>
    public required string Glyph { get; init; }
    public string Tagline { get; init; } = "";
    /// <summary>Always false in AssetHawk (every page is built); the Hawkline sidebar template still binds to it.</summary>
    public bool IsComingSoon { get; init; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public static class Modules
{
    public static readonly ModuleInfo Home = new() { Key = "home", Title = "Overview", Glyph = Ic.Home, Tagline = "Totals, types and recent changes" };
    public static readonly ModuleInfo Assets = new() { Key = "assets", Title = "Assets", Glyph = Ic.Laptop, Tagline = "Every device, with search and filters" };
    public static readonly ModuleInfo People = new() { Key = "people", Title = "People", Glyph = Ic.People, Tagline = "Who has what" };
    public static readonly ModuleInfo Import = new() { Key = "import", Title = "Import & export", Glyph = Ic.Import, Tagline = "CSV in and out (Excel, Google Sheets)" };
    public static readonly ModuleInfo Settings = new() { Key = "settings", Title = "Settings", Glyph = Ic.Settings };

    /// <summary>The sidebar sections (Settings has its own button at the bottom).</summary>
    public static readonly ModuleInfo[] Sidebar = [Home, Assets, People, Import];

    public static readonly ModuleInfo[] All = [Home, Assets, People, Import, Settings];

    public static ModuleInfo? Find(string? key) => All.FirstOrDefault(m => m.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
}
