using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AssetHawk.Models;
using AssetHawk.Services;

namespace AssetHawk.Views;

/// <summary>The asset list: search, filter by type, sort, and click a row to edit.</summary>
public sealed class AssetsView : UserControl
{
    // Kept between visits to the page.
    private static string _query = "";
    private static string _type = "all";
    private static string _status = "all";

    private readonly StackPanel _rows = new();
    private readonly TextBlock _subtitle;
    private readonly ContentControl _filters = new() { Focusable = false };
    private readonly ContentControl _statusFilters = new() { Focusable = false };
    private readonly TextBlock _shown = Ui.Text("", muted: true, size: 12.5);
    private readonly TextBox _search;

    public AssetsView()
    {
        var root = new StackPanel();

        var header = Ui.PageHeader("Assets", "",
            Ui.MakeButton(Ic.Export, "Export CSV", false, () => ImportExportView.ExportAll()),
            Ui.MakeButton(Ic.Add, "New asset", true, () => AssetEditor.New()));
        _subtitle = (TextBlock)((StackPanel)header.Children[header.Children.Count - 1]).Children[1];
        root.Children.Add(header);

        // Search + sort
        var tools = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var sort = Ui.ChipRow([("name", "Name"), ("type", "Type"), ("status", "Status"), ("person", "Person"), ("updated", "Recently updated")], App.Settings.SortBy, v =>
        {
            App.Settings.SortBy = v;
            App.Settings.Save();
            Fill();
        });
        sort.VerticalAlignment = VerticalAlignment.Center;
        sort.Margin = new Thickness(0, 8, 0, 0);
        var sortRow = new StackPanel { Orientation = Orientation.Horizontal };
        sortRow.Children.Add(Ui.Text("Sort", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(16, 0, 10, 0)));
        sortRow.Children.Add(sort);
        DockPanel.SetDock(sortRow, Dock.Right);
        tools.Children.Add(sortRow);
        tools.Children.Add(Ui.SearchBox("Search name, email, model, serial, tag…", _query, q => { _query = q; Fill(); }, out _search, 420).Also(g => g.HorizontalAlignment = HorizontalAlignment.Left));
        root.Children.Add(tools);
        root.Children.Add(_filters);
        root.Children.Add(_statusFilters);

        // Table
        var table = new StackPanel();
        table.Children.Add(HeaderRow());
        table.Children.Add(_rows);
        var card = Ui.Card(table, new Thickness(12, 8, 12, 10));
        root.Children.Add(card);
        root.Children.Add(_shown.Also(t => t.Margin = new Thickness(4, 10, 0, 0)));

        Content = root;
        Fill();

        AssetStore.Changed += OnChanged;
        Unloaded += (_, _) => AssetStore.Changed -= OnChanged;
    }

    private void OnChanged(object? sender, EventArgs e) => Fill();

    public void FocusSearch()
    {
        _search.Focus();
        _search.SelectAll();
    }

    /// <summary>Shows only one type (from the Overview page).</summary>
    public static void PresetFilter(string type, string query = "", string status = "all")
    {
        _type = type;
        _query = query;
        _status = status;
    }

    private static Grid Columns()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.2, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.8, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        return g;
    }

    public static Border StatusBadge(string status)
    {
        var (fg, bg) = AssetStatuses.Colors(status);
        return Ui.Badge(status, fg, bg);
    }

    private static Grid HeaderRow()
    {
        var g = Columns();
        g.Margin = new Thickness(10, 6, 10, 8);
        string[] titles = ["", "ASSET", "ASSIGNED TO", "STATUS", "SERIAL", "ASSET TAG"];
        for (int i = 1; i < titles.Length; i++)
            g.Children.Add(new TextBlock { Text = titles[i], Style = Ui.S("SectionLabel"), Margin = new Thickness(0) }.At(i));
        return g;
    }

    private IEnumerable<Asset> Sorted(IEnumerable<Asset> list) => App.Settings.SortBy switch
    {
        "type" => list.OrderBy(a => Array.IndexOf(AssetTypes.All, a.Type) is int i && i >= 0 ? i : 99).ThenBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase),
        "person" => list.OrderBy(a => a.IsAssigned ? 0 : 1).ThenBy(a => a.LastName, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.FirstName, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Title),
        "updated" => list.OrderByDescending(a => a.Updated),
        "status" => list.OrderBy(a => StatusOrder(a.Status)).ThenBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase),
        _ => list.OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Serial),
    };

    private static int StatusOrder(string status)
    {
        int i = AssetStatuses.All.ToList().FindIndex(x => x.Equals(status, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? 999 : i;
    }

    private void Fill()
    {
        var all = AssetStore.Assets;
        int laptops = all.Count(a => a.IsLaptop);
        int people = all.Where(a => a.IsAssigned).Select(a => a.PersonKey).Distinct().Count();
        _subtitle.Text = all.Count == 0
            ? "Nothing here yet. Add your first asset, or import a CSV from Excel or Google Sheets."
            : $"{all.Count} {(all.Count == 1 ? "asset" : "assets")} · {laptops} {(laptops == 1 ? "laptop" : "laptops")} · {people} {(people == 1 ? "person" : "people")}";

        // Type filter chips: All plus every type in use (and the current one, so it can be cleared)
        var types = all.Select(a => a.Type).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => Array.IndexOf(AssetTypes.All, t) is int i && i >= 0 ? i : 99).ThenBy(t => t).ToList();
        int unassigned = all.Count(a => !a.IsAssigned);
        if (_type == "unassigned" ? unassigned == 0 : _type != "all" && !types.Contains(_type, StringComparer.OrdinalIgnoreCase)) _type = "all";
        var options = new List<(string, string)> { ("all", $"All  {all.Count}") };
        options.AddRange(types.Select(t => (t, $"{t}  {all.Count(a => a.Type.Equals(t, StringComparison.OrdinalIgnoreCase))}")));
        if (unassigned > 0) options.Add(("unassigned", $"Unassigned  {unassigned}"));
        _filters.Content = options.Count > 2 ? Ui.ChipRow(options, _type, v => { _type = v; Fill(); }).Also(w => w.Margin = new Thickness(0, 0, 0, 8)) : null;

        // Status chips: All plus every status in use
        var statuses = all.Select(a => a.Status).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(StatusOrder).ToList();
        if (_status != "all" && !statuses.Contains(_status, StringComparer.OrdinalIgnoreCase)) _status = "all";
        var statusOptions = new List<(string, string)> { ("all", "Any status") };
        statusOptions.AddRange(statuses.Select(st => (st, $"{st}  {all.Count(a => a.Status.Equals(st, StringComparison.OrdinalIgnoreCase))}")));
        _statusFilters.Content = statuses.Count > 1 ? Ui.ChipRow(statusOptions, _status, v => { _status = v; Fill(); }).Also(w => w.Margin = new Thickness(0, 0, 0, 8)) : null;

        bool Keep(Asset a) => (_status == "all" || a.Status.Equals(_status, StringComparison.OrdinalIgnoreCase)) && _type switch
        {
            "all" => true,
            "unassigned" => !a.IsAssigned,
            _ => a.Type.Equals(_type, StringComparison.OrdinalIgnoreCase),
        };
        var shown = Sorted(all.Where(a => Keep(a) && a.Matches(_query))).ToList();
        _rows.Children.Clear();
        if (all.Count == 0)
        {
            _rows.Children.Add(Empty("No assets yet", "Add a laptop, desktop, phone or anything else you hand out, or bring in a spreadsheet.", true));
        }
        else if (shown.Count == 0)
        {
            _rows.Children.Add(Empty("No matches", _query.Length > 0 ? $"Nothing matches “{_query}”." : "No assets of this type.", false));
        }
        foreach (var a in shown) _rows.Children.Add(Row(a));
        _shown.Text = shown.Count == all.Count || all.Count == 0 ? "" : $"Showing {shown.Count} of {all.Count}";
    }

    private static FrameworkElement Empty(string title, string text, bool actions)
    {
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 36, 0, 40) };
        panel.Children.Add(Ui.TypeTile(AssetTypes.Laptop, 56).Also(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        panel.Children.Add(Ui.Text(title, size: 17, weight: FontWeights.Bold).Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 14, 0, 4); }));
        panel.Children.Add(Ui.Wrap(text, muted: true).Also(t => { t.TextAlignment = TextAlignment.Center; t.MaxWidth = 420; }));
        if (actions)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) };
            row.Children.Add(Ui.MakeButton(Ic.Add, "New asset", true, () => AssetEditor.New()));
            row.Children.Add(Ui.MakeButton(Ic.Import, "Import CSV…", false, () => ImportExportView.ImportWithPicker()).Also(b => b.Margin = new Thickness(10, 0, 0, 0)));
            panel.Children.Add(row);
        }
        return panel;
    }

    private static Button Row(Asset a)
    {
        var g = Columns();

        g.Children.Add(Ui.TypeTile(a.Type, 36).At(0));

        var what = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        what.Children.Add(Ui.Text(a.Title, weight: FontWeights.SemiBold));
        string detail = a.Type;
        if (a.IsLaptop)
        {
            var specs = new[] { a.Cpu, a.Ram, a.Ssd }.Where(s => s.Length > 0).ToList();
            if (specs.Count > 0) detail += " · " + string.Join(" · ", specs);
        }
        if (a.Encryption.Length > 0) detail += " · " + a.Encryption + (a.HasRecoveryKey ? " key saved" : "");
        what.Children.Add(Ui.Text(detail, muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 2, 0, 0)));
        g.Children.Add(what.At(1));

        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        if (a.IsAssigned)
        {
            who.Children.Add(Ui.Text(a.FullName.Length > 0 ? a.FullName : a.Email));
            if (a.FullName.Length > 0 && a.Email.Length > 0) who.Children.Add(Ui.Text(a.Email, muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 2, 0, 0)));
        }
        else who.Children.Add(Ui.Badge("Unassigned", "Brush.Warn", "Brush.WarnSoft"));
        g.Children.Add(who.At(2));

        g.Children.Add(StatusBadge(a.Status).Also(b => b.Margin = new Thickness(0, 0, 12, 0)).At(3));
        g.Children.Add(Ui.Text(a.Serial.Length > 0 ? a.Serial : "—", muted: a.Serial.Length == 0).Also(t => { t.FontFamily = new System.Windows.Media.FontFamily("Consolas, Segoe UI"); t.Margin = new Thickness(0, 0, 12, 0); }).At(4));
        g.Children.Add((a.AssetTag.Length > 0 ? (UIElement)Ui.Chip(a.AssetTag, Ic.Tag) : Ui.Text(a.IsLaptop ? "—" : "", muted: true)).At(5));

        var more = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(6), MinHeight = 30, MinWidth = 30, Content = Ui.Icon(Ic.More, 14), ToolTip = "More", HorizontalAlignment = HorizontalAlignment.Right };
        more.SetResourceReference(Control.ForegroundProperty, "Brush.TextMuted");
        System.Windows.Automation.AutomationProperties.SetName(more, "More actions for " + a.Title);
        var menu = Menu(a);
        more.Click += (_, e) => { menu.PlacementTarget = more; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; menu.IsOpen = true; e.Handled = true; };
        g.Children.Add(more.At(6));

        var row = new Button { Style = Ui.S("RowButton"), Content = g, Padding = new Thickness(10, 9, 10, 9), ContextMenu = Menu(a), ToolTip = "Click to edit" };
        System.Windows.Automation.AutomationProperties.SetName(row, $"{a.Title}, {a.AssignedTo}");
        row.Click += (_, _) => AssetEditor.Edit(a);
        row.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Delete) { AssetEditor.Delete(a); e.Handled = true; }
        };
        return row;
    }

    private static ContextMenu Menu(Asset a)
    {
        var menu = new ContextMenu();
        void Add(string glyph, string text, Action click, bool enabled = true)
        {
            var item = new MenuItem { Header = Ui.MenuHeader(glyph, text), IsEnabled = enabled };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }
        Add(Ic.Pencil, "Edit…", () => AssetEditor.Edit(a));
        Add(Ic.Copy, "Duplicate…", () => AssetEditor.Duplicate(a));
        var statusMenu = new MenuItem { Header = Ui.MenuHeader(Ic.Flag, "Set status") };
        foreach (var st in AssetStatuses.All)
        {
            var item = new MenuItem { Header = st, IsCheckable = true, IsChecked = st.Equals(a.Status, StringComparison.OrdinalIgnoreCase) };
            string chosen = st;
            item.Click += (_, _) => SetStatus(a, chosen);
            statusMenu.Items.Add(item);
        }
        menu.Items.Add(statusMenu);
        menu.Items.Add(new Separator());
        Add(Ic.Copy, "Copy serial", () => { if (Ui.Copy(a.Serial)) Toaster.Show($"Copied {a.Serial}."); }, a.Serial.Length > 0);
        Add(Ic.Key, "Copy recovery key", () =>
        {
            if (!KeyVaultUi.EnsureUnlocked()) return;
            var current = AssetStore.Find(a.Id) ?? a;
            if (current.RecoveryKey.Length == 0) { Toaster.Show("This key was saved by another Windows account and can't be read here."); return; }
            if (Ui.Copy(current.RecoveryKey)) Toaster.Show("Recovery key copied. Paste it, then copy something else so it doesn't stay on the clipboard.");
        }, a.HasRecoveryKey);
        Add(Ic.Mail, "Copy email", () => { if (Ui.Copy(a.Email)) Toaster.Show($"Copied {a.Email}."); }, a.Email.Length > 0);
        Add(Ic.Mail, "Email " + (a.FirstName.Length > 0 ? a.FirstName : "this person"), () => Open("mailto:" + a.Email), a.Email.Length > 0);
        menu.Items.Add(new Separator());
        Add(Ic.Delete, "Delete…", () => AssetEditor.Delete(a));
        return menu;
    }

    private static void SetStatus(Asset a, string status)
    {
        if (a.Status.Equals(status, StringComparison.OrdinalIgnoreCase) || !ServerUi.CanChange()) return;
        var copy = a.Clone();
        copy.Status = status;
        AssetStore.Save(copy);
        Toaster.Show($"{a.Title} is now {status.ToLowerInvariant()}.");
    }

    private static void Open(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { Toaster.Show("Couldn't open your email app: " + ex.Message); }
    }
}
