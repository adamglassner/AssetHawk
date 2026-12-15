using System.Windows;
using System.Windows.Controls;
using AssetHawk.Models;
using AssetHawk.Services;

namespace AssetHawk.Views;

/// <summary>Overview: totals, a breakdown by type, and what changed recently.</summary>
public sealed class HomeView : UserControl
{
    public HomeView()
    {
        Build();
        AssetStore.Changed += OnChanged;
        Unloaded += (_, _) => AssetStore.Changed -= OnChanged;
    }

    private void OnChanged(object? sender, EventArgs e) => Build();

    private static string Greeting()
    {
        int h = DateTime.Now.Hour;
        return h < 12 ? "Good morning" : h < 17 ? "Good afternoon" : "Good evening";
    }

    private void Build()
    {
        var all = AssetStore.Assets;
        var root = new StackPanel();

        // ----- Hero -----
        var hero = new Border { CornerRadius = new CornerRadius(18), Padding = new Thickness(30, 26, 30, 26), Margin = new Thickness(0, 0, 0, 20) };
        hero.SetResourceReference(Border.BackgroundProperty, "Brush.Hero");
        var heroDock = new DockPanel();
        var heroButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        heroButtons.Children.Add(Ui.MakeButton(Ic.Add, "New asset", true, () => AssetEditor.New()));
        heroButtons.Children.Add(Ui.MakeButton(Ic.Import, "Import CSV…", false, () => ImportExportView.ImportWithPicker()).Also(b =>
        {
            b.Margin = new Thickness(10, 0, 0, 0);
            b.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
            b.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
            b.SetResourceReference(ForegroundProperty, "Brush.HeroText");
        }));
        DockPanel.SetDock(heroButtons, Dock.Right);
        heroDock.Children.Add(heroButtons);
        var heroText = new StackPanel();
        heroText.Children.Add(Ui.Text(Greeting(), size: 13.5, brushKey: "Brush.HeroMuted"));
        heroText.Children.Add(new TextBlock { Text = "Asset overview", Style = Ui.S("PageTitle"), Margin = new Thickness(0, 4, 0, 6) }
            .Also(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.HeroText")));
        int unassigned = all.Count(a => !a.IsAssigned);
        heroText.Children.Add(Ui.Wrap(all.Count == 0
                ? "Start by adding the laptops, desktops and phones you hand out. Everything is saved on this PC."
                : $"You're tracking {all.Count} {(all.Count == 1 ? "asset" : "assets")}" + (unassigned > 0 ? $", and {unassigned} {(unassigned == 1 ? "is" : "are")} unassigned." : ", all assigned to someone."))
            .Also(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.HeroMuted")));
        heroDock.Children.Add(heroText);
        hero.Child = heroDock;
        root.Children.Add(hero);

        if (AssetStore.Problem is string problem)
        {
            var warn = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 16) };
            warn.SetResourceReference(Border.BackgroundProperty, "Brush.WarnSoft");
            var row = new DockPanel();
            row.Children.Add(Ui.Icon(Ic.Warning, 16, "Brush.Warn").Also(i => { i.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(i, Dock.Left); }));
            row.Children.Add(Ui.Wrap(problem));
            warn.Child = row;
            root.Children.Add(warn);
        }

        // ----- KPIs -----
        int people = all.Where(a => a.IsAssigned).Select(a => a.PersonKey).Distinct().Count();
        var kpis = new UniformGrid4();
        kpis.Add(Kpi(Ic.Apps, "Total assets", all.Count, null, () => Go("all")));
        kpis.Add(Kpi(Ic.Laptop, "Laptops", all.Count(a => a.IsLaptop), null, () => Go(AssetTypes.Laptop)));
        kpis.Add(Kpi(Ic.People, "People", people, null, () => MainWindow.Instance?.GoTo("people")));
        kpis.Add(Kpi(Ic.Tag, "Unassigned", unassigned, unassigned > 0 ? "Brush.Warn" : null, () => Go(unassigned > 0 ? "unassigned" : "all")));
        root.Children.Add(kpis.Grid);

        // ----- By status -----
        if (all.Count > 0)
        {
            var statusRow = new WrapPanel();
            var order = AssetStatuses.All.ToList();
            foreach (var g in all.GroupBy(a => a.Status, StringComparer.OrdinalIgnoreCase)
                                 .OrderBy(g => order.FindIndex(x => x.Equals(g.Key, StringComparison.OrdinalIgnoreCase)) is int i && i >= 0 ? i : 999))
            {
                var (fg, bg) = AssetStatuses.Colors(g.Key);
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(Ui.Text(g.Count().ToString(), size: 15, weight: FontWeights.Bold, brushKey: fg).Also(t => t.Margin = new Thickness(0, 0, 8, 0)));
                content.Children.Add(Ui.Text(g.Key, brushKey: fg));
                var pill = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 8, 16, 8), Child = content };
                pill.SetResourceReference(Border.BackgroundProperty, bg);
                var b = new Button { Style = Ui.S("CardButton"), Content = pill, Margin = new Thickness(0, 0, 10, 10), ToolTip = $"Show assets that are {g.Key.ToLowerInvariant()}" };
                System.Windows.Automation.AutomationProperties.SetName(b, $"{g.Key}: {g.Count()}");
                string st = g.Key;
                b.Click += (_, _) => { AssetsView.PresetFilter("all", status: st); MainWindow.Instance?.GoTo("assets", force: true); };
                statusRow.Children.Add(b);
            }
            var statusCard = new StackPanel();
            statusCard.Children.Add(Ui.CardHeader(Ic.Flag, "By status"));
            statusCard.Children.Add(statusRow);
            root.Children.Add(Ui.Card(statusCard, new Thickness(20, 18, 20, 10)).Also(c => c.Margin = new Thickness(0, 20, 0, 0)));
        }

        // ----- By type + recent -----
        var two = new Grid { Margin = new Thickness(0, 20, 0, 0) };
        two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });

        var byType = new StackPanel();
        byType.Children.Add(Ui.CardHeader(Ic.Apps, "By type"));
        var groups = all.GroupBy(a => a.Type).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).ToList();
        if (groups.Count == 0) byType.Children.Add(Ui.Wrap("Types show up here once you add assets.", muted: true));
        int max = groups.Count == 0 ? 1 : groups.Max(g => g.Count());
        foreach (var g in groups)
        {
            var b = new Button { Style = Ui.S("RowButton"), BorderThickness = new Thickness(0), Padding = new Thickness(8, 7, 8, 7), ToolTip = $"Show {g.Key.ToLowerInvariant()} assets" };
            string type = g.Key;
            b.Click += (_, _) => Go(type);
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            row.Children.Add(Ui.TypeTile(g.Key, 28).At(0));
            row.Children.Add(Ui.Text(g.Key).At(1));
            row.Children.Add(Ui.Progress(100.0 * g.Count() / max, 8).Also(p => { p.VerticalAlignment = VerticalAlignment.Center; p.Margin = new Thickness(0, 0, 12, 0); }).At(2));
            row.Children.Add(Ui.Text(g.Count().ToString(), weight: FontWeights.SemiBold).Also(t => t.HorizontalAlignment = HorizontalAlignment.Right).At(3));
            b.Content = row;
            byType.Children.Add(b);
        }
        two.Children.Add(Ui.Card(byType).At(0));

        var recent = new StackPanel();
        recent.Children.Add(Ui.CardHeader(Ic.History, "Recently updated",
            Ui.MakeButton(Ic.ChevronRight, "All assets", false, () => Go("all")).Also(b => b.Padding = new Thickness(10, 5, 12, 5))));
        var latest = all.OrderByDescending(a => a.Updated).Take(6).ToList();
        if (latest.Count == 0) recent.Children.Add(Ui.Wrap("Nothing yet. New and edited assets show up here.", muted: true));
        foreach (var a in latest)
        {
            var b = new Button { Style = Ui.S("RowButton"), BorderThickness = new Thickness(0), Padding = new Thickness(8, 7, 8, 7), ToolTip = "Edit" };
            var asset = a;
            b.Click += (_, _) => AssetEditor.Edit(asset);
            var row = new DockPanel();
            row.Children.Add(Ui.TypeTile(a.Type, 32).Also(t => { t.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(t, Dock.Left); }));
            row.Children.Add(Ui.Text(When(a.Updated), muted: true, size: 12).Also(t => { t.Margin = new Thickness(12, 0, 0, 0); DockPanel.SetDock(t, Dock.Right); }));
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Ui.Text(a.Title, weight: FontWeights.SemiBold));
            text.Children.Add(Ui.Text(a.AssignedTo + (a.Serial.Length > 0 ? " · " + a.Serial : ""), muted: true, size: 12));
            row.Children.Add(text);
            b.Content = row;
            recent.Children.Add(b);
        }
        two.Children.Add(Ui.Card(recent).At(2));
        root.Children.Add(two);

        Content = root;
    }

    private static void Go(string type)
    {
        AssetsView.PresetFilter(type);
        MainWindow.Instance?.GoTo("assets", force: true);
    }

    /// <summary>"Today, 2:08 PM", "Yesterday", "Dec 3".</summary>
    public static string When(DateTime t)
    {
        if (t.Date == DateTime.Today) return "Today, " + t.ToString("h:mm tt");
        if (t.Date == DateTime.Today.AddDays(-1)) return "Yesterday";
        return t.Year == DateTime.Today.Year ? t.ToString("MMM d") : t.ToString("MMM d, yyyy");
    }

    private static Button Kpi(string glyph, string label, int value, string? valueBrush, Action click)
    {
        var panel = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(Ui.Icon(glyph, 15, "Brush.Accent").Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
        top.Children.Add(Ui.Text(label, muted: true));
        panel.Children.Add(top);
        panel.Children.Add(new TextBlock { Text = value.ToString("N0"), Style = Ui.S("BigNumber") }.Also(t => t.SetResourceReference(TextBlock.ForegroundProperty, valueBrush ?? "Brush.Text")));
        var b = new Button { Style = Ui.S("CardButton"), Content = Ui.Card(panel, new Thickness(18, 16, 18, 14)) };
        System.Windows.Automation.AutomationProperties.SetName(b, $"{label}: {value}");
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Four equal columns with gaps.</summary>
    private sealed class UniformGrid4
    {
        public Grid Grid { get; } = new();
        private int _n;

        public UniformGrid4()
        {
            for (int i = 0; i < 7; i++)
                Grid.ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 1 ? new GridLength(16) : new GridLength(1, GridUnitType.Star) });
        }

        public void Add(UIElement e) => Grid.Children.Add(e.At(2 * _n++));
    }
}
