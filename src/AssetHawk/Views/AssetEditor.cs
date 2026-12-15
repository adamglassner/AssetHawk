using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using AssetHawk.Models;
using AssetHawk.Services;

namespace AssetHawk.Views;

/// <summary>Add or edit an asset: who has it, what it is, its status, (for laptops) specs and asset tag, and (laptops and desktops) its disk encryption key.</summary>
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

    private const string CustomChip = "\u0001custom";
    private readonly WrapPanel _statuses;
    private readonly TextBox _customStatus = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0), MaxLength = 40 };

    private readonly StackPanel _encryptionPanel = new();
    private readonly WrapPanel _encryption;
    private readonly PasswordBox _keyHidden = new();
    private readonly TextBox _keyShown = new() { Visibility = Visibility.Collapsed, FontFamily = new System.Windows.Media.FontFamily("Consolas, Segoe UI") };
    private readonly TextBox _keyId = new() { FontFamily = new System.Windows.Media.FontFamily("Consolas, Segoe UI") };
    private readonly StackPanel _keyPanel = new();
    private FrameworkElement? _keyIdField;
    private bool _keyEdited, _syncingKey;
    private StackPanel? _keyField;
    private Button? _unlockButton;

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

        // ----- Status -----
        string status = _asset.Status.Length > 0 ? _asset.Status : AssetStatuses.InUse;
        var statusOptions = AssetStatuses.All.Concat(AssetStore.Assets.Select(a => a.Status)).Append(status)
            .Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Select(x => (x, x)).ToList();
        statusOptions.Add((CustomChip, "+ New status…"));
        _statuses = new WrapPanel();
        SetChips(_statuses, statusOptions, status);
        foreach (var r in _statuses.Children.OfType<RadioButton>()) r.Checked += (_, _) => StatusChanged();
        SetName(_customStatus, "New status name");
        var statusPanel = new StackPanel();
        statusPanel.Children.Add(_statuses);
        statusPanel.Children.Add(_customStatus);
        Body.Children.Add(Field("Status", statusPanel, hint: "Add your own statuses here or in Settings."));

        // ----- Laptop details -----
        _laptop.Children.Add(SectionBlock(Ic.Laptop, "Laptop details", null));
        _laptop.Children.Add(Pair(Field("RAM", _ram, hint: "16 GB"), Field("CPU", _cpu, hint: "Intel Core i7-1365U")));
        _laptop.Children.Add(Pair(Field("Graphics", _graphics, hint: "Intel Iris Xe, NVIDIA RTX 4060…"), Field("SSD", _ssd, hint: "512 GB")));
        _laptop.Children.Add(Field("Asset tag", _tag, hint: "The number on your company's asset sticker."));
        Body.Children.Add(_laptop);

        // ----- Disk encryption (laptops and desktops) -----
        _encryptionPanel.Children.Add(SectionBlock(Ic.ShieldLock, "Disk encryption", "Recovery keys are saved encrypted for your Windows account and hidden until you click the eye."));
        string enc = Encryptions.Canonical(_asset.Encryption);
        _encryption = new WrapPanel();
        SetChips(_encryption, new[] { ("", "Not set") }.Concat(Encryptions.All.Select(e => (e, e))), enc);
        foreach (var r in _encryption.Children.OfType<RadioButton>()) r.Checked += (_, _) => EncryptionChanged();
        _encryptionPanel.Children.Add(Field("Encryption", _encryption));

        _keyHidden.Password = _asset.RecoveryKey;
        _keyShown.Text = _asset.RecoveryKey;
        SetName(_keyShown, "Recovery key");
        System.Windows.Automation.AutomationProperties.SetName(_keyHidden, "Recovery key");
        SetName(_keyId, "Recovery key ID");
        _keyHidden.PasswordChanged += (_, _) => { if (_syncingKey) return; _keyEdited = true; _syncingKey = true; _keyShown.Text = _keyHidden.Password; _syncingKey = false; };
        _keyShown.TextChanged += (_, _) => { if (_syncingKey) return; _keyEdited = true; _syncingKey = true; _keyHidden.Password = _keyShown.Text; _syncingKey = false; };
        var keyBox = new Grid();
        keyBox.ColumnDefinitions.Add(new ColumnDefinition());
        keyBox.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        keyBox.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        keyBox.Children.Add(_keyHidden.At(0));
        keyBox.Children.Add(_keyShown.At(0));
        var eye = SmallButton(Ic.Eye, "Show the key");
        eye.Click += (_, _) =>
        {
            if (!UnlockIfNeeded()) return;
            bool show = _keyShown.Visibility != Visibility.Visible;
            _keyShown.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _keyHidden.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            ((TextBlock)eye.Content).Text = show ? Ic.EyeOff : Ic.Eye;
            eye.ToolTip = show ? "Hide the key" : "Show the key";
        };
        var copy = SmallButton(Ic.Copy, "Copy the key");
        copy.Click += (_, _) =>
        {
            if (!UnlockIfNeeded()) return;
            if (_keyHidden.Password.Length > 0 && Ui.Copy(_keyHidden.Password)) Toaster.Show("Recovery key copied. Paste it, then copy something else so it doesn't stay on the clipboard.");
        };
        keyBox.Children.Add(eye.At(1));
        keyBox.Children.Add(copy.At(2));
        string keyHint = _asset.RecoveryKeyLocked
            ? "A key is saved and locked with the master password. Click the eye or Unlock to see it."
            : _asset.RecoveryKeyUnreadable
                ? "A key is saved, but it was saved by another Windows account or PC, so it can't be shown here. Type a new key to replace it, or leave this empty to keep it."
                : "";
        _keyPanel.Children.Add(Field("Recovery key", keyBox, hint: keyHint.Length > 0 ? keyHint : null).Also(f => _keyField = f));
        if (_asset.RecoveryKeyLocked)
        {
            _unlockButton = Ui.MakeButton(Ic.Unlock, "Unlock…", false, () => UnlockIfNeeded());
            _unlockButton.Margin = new Thickness(6, 0, 0, 0);
            keyBox.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            keyBox.Children.Add(_unlockButton.At(3));
        }
        _keyId.Text = _asset.RecoveryKeyId;
        _keyIdField = Field("Recovery key ID", _keyId, hint: "BitLocker shows this on the recovery screen (the first 8 characters are enough).");
        _keyPanel.Children.Add(_keyIdField);
        _encryptionPanel.Children.Add(_keyPanel);
        Body.Children.Add(_encryptionPanel);

        TypeChanged();
        StatusChanged();
        EncryptionChanged();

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

    internal void PickStatus(string status)
    {
        foreach (var r in _statuses.Children.OfType<RadioButton>())
            if ((r.Tag as string) == status) r.IsChecked = true;
    }

    internal void TypeCustomStatus(string name) { PickStatus(CustomChip); _customStatus.Text = name; }

    internal void PickEncryption(string encryption)
    {
        foreach (var r in _encryption.Children.OfType<RadioButton>())
            if ((r.Tag as string) == encryption) r.IsChecked = true;
    }

    internal void TypeKey(string key) => _keyHidden.Password = key;

    internal bool EncryptionSectionVisible => _encryptionPanel.Visibility == Visibility.Visible;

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
        _encryptionPanel.Visibility = AssetTypes.HasEncryption(CurrentType()) ? Visibility.Visible : Visibility.Collapsed;
        HeaderGlyph = AssetTypes.Glyph(CurrentType());
    }

    private Button SmallButton(string glyph, string tip)
    {
        var b = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(8), MinHeight = 34, MinWidth = 34, Margin = new Thickness(6, 0, 0, 0), ToolTip = tip, Content = Ui.Icon(glyph, 14) };
        b.SetResourceReference(ForegroundProperty, "Brush.TextMuted");
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        return b;
    }

    /// <summary>Asks for the master password when this asset's key is locked, then shows it. False when it stays locked.</summary>
    private bool UnlockIfNeeded()
    {
        if (!_asset.RecoveryKeyLocked || _keyEdited) return true;
        if (!KeyVaultUi.EnsureUnlocked()) return false;
        _asset.Reopen();
        _syncingKey = true;
        _keyHidden.Password = _asset.RecoveryKey;
        _keyShown.Text = _asset.RecoveryKey;
        _syncingKey = false;
        if (_unlockButton != null) _unlockButton.Visibility = Visibility.Collapsed;
        if (_keyField != null && _keyField.Children.Count > 2) _keyField.Children.RemoveAt(2); // the "locked" hint
        return true;
    }

    private string CurrentStatus()
    {
        string picked = Selected(_statuses) ?? AssetStatuses.InUse;
        return picked == CustomChip ? _customStatus.Text.Trim() : picked;
    }

    private void StatusChanged()
    {
        bool custom = Selected(_statuses) == CustomChip;
        _customStatus.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        if (custom && IsLoaded) _customStatus.Focus();
    }

    private string CurrentEncryption() => Selected(_encryption) ?? "";

    private void EncryptionChanged()
    {
        string e = CurrentEncryption();
        bool unreadable = _asset.RecoveryKeyUnreadable && !_keyEdited;
        _keyPanel.Visibility = e.Length > 0 || _keyHidden.Password.Length > 0 || unreadable ? Visibility.Visible : Visibility.Collapsed;
        if (_keyIdField != null) _keyIdField.Visibility = e == Encryptions.FileVault ? Visibility.Collapsed : Visibility.Visible;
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
        if (a.CanHaveEncryption && a.Encryption.Length == 0 && a.RecoveryKey.Length > 0)
            return "Pick BitLocker, FileVault or Other for the recovery key.";
        if (a.CanHaveEncryption && a.RecoveryKey.Length > 0 && Encryptions.Tidy(a.Encryption, a.RecoveryKey).Error is string keyError)
            return keyError;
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
        if (SyncService.ReadOnly) return "Your account on AssetHawk Server is view-only, so changes can't be saved.";
        var a = _asset;
        a.FirstName = _first.Text; a.LastName = _last.Text; a.Email = _email.Text;
        a.Type = CurrentType();
        a.Manufacturer = _manufacturer.Text; a.Model = _model.Text; a.Serial = _serial.Text;
        a.Ram = _ram.Text; a.Cpu = _cpu.Text; a.Graphics = _graphics.Text; a.Ssd = _ssd.Text; a.AssetTag = _tag.Text;
        string status = CurrentStatus();
        if (status.Length == 0) return "Type a name for the new status.";
        if (status.Length > 40) return "Keep status names under 40 characters.";
        a.Status = status;
        a.Encryption = CurrentEncryption();
        a.RecoveryKeyId = _keyId.Text;
        if (_keyEdited && _keyHidden.Password.Length > 0 && KeyProtector.IsLocked && !KeyVaultUi.EnsureUnlocked())
            return "Unlock the recovery keys with the master password to save a new key.";
        // An unreadable key (saved by another account, or locked) is kept unless a new one is typed.
        if (_keyEdited || !a.RecoveryKeyUnreadable) a.RecoveryKey = _keyHidden.Password;
        a.Normalize();
        if (Validate(a) is string error) return error;
        if (a.RecoveryKey.Length > 0 && !a.RecoveryKeyUnreadable)
        {
            var (tidy, _) = Encryptions.Tidy(a.Encryption, a.RecoveryKey);
            if (tidy != a.RecoveryKey) a.RecoveryKey = tidy;
        }
        return null;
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
            if (!ServerUi.CanChange()) return;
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
        if (!ServerUi.CanChange()) return;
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
