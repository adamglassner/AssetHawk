using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using AssetHawk.Models;
using AssetHawk.Services;

namespace AssetHawk.Views;

/// <summary>Add or edit an asset: who has it, what it is, and (for laptops) its specs and asset tag.</summary>
public sealed class AssetEditor : DialogShell
{
    private readonly Asset _asset;
    private readonly bool _isNew;

    private readonly TextBox _first = new(), _last = new(), _email = new();
    private readonly TextBox _manufacturer = new(), _model = new(), _serial = new();
    private readonly TextBox _ram = new(), _cpu = new(), _graphics = new(), _ssd = new(), _tag = new();
    private readonly TextBox _otherType = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
    private readonly WrapPanel _types;
    private readonly StackPanel _laptop = new();

    /// <summary>The saved asset (a copy of the one passed in, with the changes).</summary>
    public Asset Result => _asset;

    /// <param name="asset">The asset to edit; null for a new one.</param>
    /// <param name="asCopy">True when <paramref name="asset"/> is a prefilled copy that will be added as a new asset.</param>
    public AssetEditor(Asset? asset = null, bool asCopy = false)
        : base(asset == null || asCopy ? "New asset" : "Edit asset",
               asset == null || asCopy ? "Who has it, what it is, and its serial number." : asset.Title + (asset.IsAssigned ? " · " + asset.AssignedTo : ""),
               allowDelete: asset != null && !asCopy, asset == null || asCopy ? "Add asset" : "Save", width: 620)
    {
        _isNew = asset == null || asCopy;
        _asset = asset?.Clone() ?? new Asset();
        HeaderGlyph = AssetTypes.Glyph(_asset.Type);

        _first.Text = _asset.FirstName; _last.Text = _asset.LastName; _email.Text = _asset.Email;
        _manufacturer.Text = _asset.Manufacturer; _model.Text = _asset.Model; _serial.Text = _asset.Serial;
        _ram.Text = _asset.Ram; _cpu.Text = _asset.Cpu; _graphics.Text = _asset.Graphics; _ssd.Text = _asset.Ssd; _tag.Text = _asset.AssetTag;
        SetName(_first, "First name"); SetName(_last, "Last name"); SetName(_email, "Email");
        SetName(_manufacturer, "Manufacturer"); SetName(_model, "Model"); SetName(_serial, "Serial number");
        SetName(_ram, "RAM"); SetName(_cpu, "CPU"); SetName(_graphics, "Graphics"); SetName(_ssd, "SSD"); SetName(_tag, "Asset tag"); SetName(_otherType, "Other type");

        // ----- Assigned to -----
        Section(Ic.Person, "Assigned to", "Leave blank for spare or unassigned equipment.");
        Body.Children.Add(Pair(Field("First name", _first), Field("Last name", _last)));
        Body.Children.Add(Field("Email", _email));

        // ----- Device -----
        Section(AssetTypes.Glyph(AssetTypes.Laptop), "Device", null);
        bool known = AssetTypes.All.Contains(_asset.Type);
        string selected = known ? _asset.Type : AssetTypes.Other;
        if (!known) { _otherType.Text = _asset.Type; _otherType.Visibility = Visibility.Visible; }
        _types = Chips(AssetTypes.All, selected);
        foreach (var r in _types.Children.OfType<RadioButton>()) r.Checked += (_, _) => TypeChanged();
        var typePanel = new StackPanel();
        typePanel.Children.Add(_types);
        typePanel.Children.Add(_otherType);
        Body.Children.Add(Field("Type of asset", typePanel, required: true));
        Body.Children.Add(Pair(Field("Manufacturer", _manufacturer, hint: "Dell, Lenovo, HP, Apple…"), Field("Model", _model, hint: "Latitude 7440, ThinkPad T14…")));
        Body.Children.Add(Field("Serial", _serial, hint: "Dell calls it the service tag."));

        // ----- Laptop details -----
        _laptop.Children.Add(SectionBlock(Ic.Laptop, "Laptop details", null));
        _laptop.Children.Add(Pair(Field("RAM", _ram, hint: "16 GB"), Field("CPU", _cpu, hint: "Intel Core i7-1365U")));
        _laptop.Children.Add(Pair(Field("Graphics", _graphics, hint: "Intel Iris Xe, NVIDIA RTX 4060…"), Field("SSD", _ssd, hint: "512 GB")));
        _laptop.Children.Add(Field("Asset tag", _tag, hint: "The number on your company's asset sticker."));
        Body.Children.Add(_laptop);
        TypeChanged();

        Loaded += (_, _) => { if (_isNew && asCopy) _serial.Focus(); else _first.Focus(); };
    }

    // ----- For the self-test and screenshots -----
    internal bool LaptopSectionVisible => _laptop.Visibility == Visibility.Visible;

    internal void PickType(string type)
    {
        foreach (var r in _types.Children.OfType<RadioButton>())
            if ((r.Tag as string) == type) r.IsChecked = true;
    }

    internal string? Check() => TrySave();

    private static void SetName(TextBox box, string name) => System.Windows.Automation.AutomationProperties.SetName(box, name);

    private string CurrentType()
    {
        string picked = Selected(_types) ?? AssetTypes.Other;
        if (picked == AssetTypes.Other && _otherType.Text.Trim().Length > 0) return AssetTypes.Canonical(_otherType.Text);
        return picked;
    }

    private void TypeChanged()
    {
        string picked = Selected(_types) ?? AssetTypes.Other;
        _otherType.Visibility = picked == AssetTypes.Other ? Visibility.Visible : Visibility.Collapsed;
        _laptop.Visibility = AssetTypes.IsLaptop(CurrentType()) ? Visibility.Visible : Visibility.Collapsed;
        HeaderGlyph = AssetTypes.Glyph(CurrentType());
    }

    private void Section(string glyph, string title, string? note) => Body.Children.Add(SectionBlock(glyph, title, note));

    private static FrameworkElement SectionBlock(string glyph, string title, string? note)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 12) };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Ui.Icon(glyph, 14, "Brush.Accent").Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
        row.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), Style = Ui.S("SectionLabel"), VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(row);
        if (note != null) panel.Children.Add(Ui.Wrap(note, muted: true, size: 12).Also(t => t.Margin = new Thickness(22, 3, 0, 0)));
        return panel;
    }

    private static StackPanel Field(string label, UIElement input, string? hint = null, bool required = false)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        var text = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        text.Inlines.Add(label);
        if (required)
        {
            var star = new Run(" *");
            star.SetResourceReference(TextElement.ForegroundProperty, "Brush.Danger");
            text.Inlines.Add(star);
        }
        panel.Children.Add(text);
        panel.Children.Add(input);
        if (!string.IsNullOrEmpty(hint)) panel.Children.Add(Ui.Wrap(hint, muted: true, size: 12).Also(h => h.Margin = new Thickness(0, 5, 0, 0)));
        return panel;
    }

    private static Grid Pair(FrameworkElement left, FrameworkElement right)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(left.At(0));
        g.Children.Add(right.At(2));
        return g;
    }

    private static readonly Regex EmailPattern = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    /// <summary>Checks an asset before it's saved. Returns an error message, or null when it's fine. Also used by the self-test.</summary>
    public static string? Validate(Asset a)
    {
        if (a.Email.Length > 0 && !EmailPattern.IsMatch(a.Email)) return "That email address doesn't look right.";
        if (a.LastName.Length > 0 && a.FirstName.Length == 0) return "Add a first name too, or leave both names blank.";
        if (a.Manufacturer.Length == 0 && a.Model.Length == 0 && a.Serial.Length == 0)
            return "Fill in at least the manufacturer, model or serial, so you can tell this asset apart.";
        if (AssetStore.SerialInUse(a.Serial, a.Id) is { } dupe)
            return $"Serial {a.Serial} is already used by {dupe.Title} ({dupe.AssignedTo}).";
        if (a.IsLaptop && AssetStore.TagInUse(a.AssetTag, a.Id) is { } tagged)
            return $"Asset tag {a.AssetTag} is already on {tagged.Title} ({tagged.AssignedTo}).";
        return null;
    }

    protected override string? TrySave()
    {
        var a = _asset;
        a.FirstName = _first.Text; a.LastName = _last.Text; a.Email = _email.Text;
        a.Type = CurrentType();
        a.Manufacturer = _manufacturer.Text; a.Model = _model.Text; a.Serial = _serial.Text;
        a.Ram = _ram.Text; a.Cpu = _cpu.Text; a.Graphics = _graphics.Text; a.Ssd = _ssd.Text; a.AssetTag = _tag.Text;
        a.Normalize();
        return Validate(a);
    }

    // ----- Entry points used around the app -----

    /// <summary>Opens the editor for a new asset and saves it. Returns the new asset, or null when cancelled.</summary>
    public static Asset? New()
    {
        var dlg = new AssetEditor();
        if (dlg.ShowDialog() != true) return null;
        AssetStore.Save(dlg.Result);
        Toaster.Show($"Added {dlg.Result.Title}.");
        return dlg.Result;
    }

    /// <summary>Opens the editor for an existing asset; saves or deletes it.</summary>
    public static void Edit(Asset asset)
    {
        var dlg = new AssetEditor(asset);
        if (dlg.ShowDialog() != true) return;
        if (dlg.DeleteRequested)
        {
            AssetStore.Delete(asset);
            Toaster.Show($"Deleted {asset.Title}.");
            return;
        }
        AssetStore.Save(dlg.Result);
        Toaster.Show($"Saved {dlg.Result.Title}.");
    }

    /// <summary>Asks first, then deletes.</summary>
    public static void Delete(Asset asset)
    {
        if (!Prompts.Confirm("Delete asset?", $"{asset.Title}{(asset.Serial.Length > 0 ? " (serial " + asset.Serial + ")" : "")} will be removed from AssetHawk. This can't be undone.", "Delete")) return;
        AssetStore.Delete(asset);
        Toaster.Show($"Deleted {asset.Title}.");
    }

    /// <summary>A new asset with some fields filled in already (e.g. the person, from the People page).</summary>
    public static void NewFor(Asset template)
    {
        template.Id = Guid.NewGuid().ToString("N");
        var dlg = new AssetEditor(template, asCopy: true);
        if (dlg.ShowDialog() != true || dlg.DeleteRequested) return;
        AssetStore.Save(dlg.Result);
        Toaster.Show($"Added {dlg.Result.Title}.");
    }

    /// <summary>Opens the editor prefilled with a copy (same person and model, new serial).</summary>
    public static void Duplicate(Asset asset)
    {
        var copy = asset.Clone();
        copy.Id = Guid.NewGuid().ToString("N");
        copy.Serial = "";
        copy.AssetTag = "";
        var dlg = new AssetEditor(copy, asCopy: true);
        if (dlg.ShowDialog() != true || dlg.DeleteRequested) return;
        AssetStore.Save(dlg.Result);
        Toaster.Show($"Added {dlg.Result.Title}.");
    }
}
