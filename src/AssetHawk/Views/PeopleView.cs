using System.Windows;
using System.Windows.Controls;
using AssetHawk.Models;
using AssetHawk.Services;

namespace AssetHawk.Views;

/// <summary>Who has what: one card per person (grouped by email, or by name when there's no email).</summary>
public sealed class PeopleView : UserControl
{
    private static string _query = "";
    private readonly WrapPanel _cards = new();
    private readonly TextBlock _subtitle;

    public PeopleView()
    {
        var root = new StackPanel();
        var header = Ui.PageHeader("People", "", Ui.MakeButton(Ic.Add, "New asset", true, () => AssetEditor.New()));
        _subtitle = (TextBlock)((StackPanel)header.Children[header.Children.Count - 1]).Children[1];
        root.Children.Add(header);
        root.Children.Add(Ui.SearchBox("Search people", _query, q => { _query = q; Fill(); }, out _, 360)
            .Also(g => { g.HorizontalAlignment = HorizontalAlignment.Left; g.Margin = new Thickness(0, 0, 0, 16); }));
        root.Children.Add(_cards);
        Content = root;
        Fill();
        AssetStore.Changed += OnChanged;
        Unloaded += (_, _) => AssetStore.Changed -= OnChanged;
    }

    private void OnChanged(object? sender, EventArgs e) => Fill();

    private void Fill()
    {
        var groups = AssetStore.Assets.Where(a => a.IsAssigned)
            .GroupBy(a => a.PersonKey)
            .Select(g => g.OrderByDescending(a => a.Updated).ToList())
            .OrderBy(g => g[0].LastName.Length > 0 ? g[0].LastName : g[0].AssignedTo, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(g => g[0].FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var unassigned = AssetStore.Assets.Where(a => !a.IsAssigned).ToList();
        _subtitle.Text = groups.Count == 0 && unassigned.Count == 0
            ? "People show up here when you assign assets to them."
            : $"{groups.Count} {(groups.Count == 1 ? "person has" : "people have")} equipment" + (unassigned.Count > 0 ? $" · {unassigned.Count} unassigned" : "");

        _cards.Children.Clear();
        foreach (var g in groups.Where(g => g.Any(a => a.Matches(_query)) || Person(g[0]).Contains(_query, StringComparison.OrdinalIgnoreCase)))
            _cards.Children.Add(Card(g, false));
        if (unassigned.Count > 0 && (_query.Length == 0 || "unassigned spare".Contains(_query, StringComparison.OrdinalIgnoreCase) || unassigned.Any(a => a.Matches(_query))))
            _cards.Children.Add(Card(unassigned, true));
        if (_cards.Children.Count == 0)
            _cards.Children.Add(Ui.Wrap(_query.Length > 0 ? $"Nobody matches “{_query}”." : "Nobody yet. Add an asset with a name or email to see it here.", muted: true));
    }

    private static string Person(Asset a) => $"{a.FullName} {a.Email}";

    private static FrameworkElement Card(List<Asset> assets, bool spare)
    {
        var first = assets[0];
        // Use the most complete name and email in the group
        string name = assets.Select(a => a.FullName).FirstOrDefault(n => n.Length > 0) ?? "";
        string email = assets.Select(a => a.Email).FirstOrDefault(e => e.Length > 0) ?? "";

        var panel = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var circle = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(21), Margin = new Thickness(0, 0, 12, 0) };
        circle.SetResourceReference(Border.BackgroundProperty, spare ? "Brush.WarnSoft" : "Brush.Accent");
        circle.Child = spare
            ? Ui.Icon(Ic.Archive, 18, "Brush.Warn").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center)
            : Ui.Text(Initials(name, email), size: 15, weight: FontWeights.SemiBold, brushKey: "Brush.AccentText").Also(t => t.HorizontalAlignment = HorizontalAlignment.Center);
        DockPanel.SetDock(circle, Dock.Left);
        head.Children.Add(circle);

        if (!spare)
        {
            var add = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(7), MinHeight = 32, MinWidth = 32, Content = Ui.Icon(Ic.Add, 14), ToolTip = "Give " + (first.FirstName.Length > 0 ? first.FirstName : "them") + " another asset", VerticalAlignment = VerticalAlignment.Top };
            add.SetResourceReference(Control.ForegroundProperty, "Brush.Accent");
            System.Windows.Automation.AutomationProperties.SetName(add, "New asset for " + (name.Length > 0 ? name : email));
            add.Click += (_, _) => AssetEditor.NewFor(new Asset { FirstName = first.FirstName, LastName = first.LastName, Email = email });
            DockPanel.SetDock(add, Dock.Right);
            head.Children.Add(add);
        }

        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        who.Children.Add(Ui.Text(spare ? "Unassigned" : name.Length > 0 ? name : email, size: 15, weight: FontWeights.SemiBold));
        string sub = spare ? "Spare and shared equipment" : name.Length > 0 && email.Length > 0 ? email : "";
        sub += (sub.Length > 0 ? " · " : "") + $"{assets.Count} {(assets.Count == 1 ? "asset" : "assets")}";
        who.Children.Add(Ui.Text(sub, muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 2, 0, 0)));
        head.Children.Add(who);
        panel.Children.Add(head);

        foreach (var a in assets)
        {
            var b = new Button { Style = Ui.S("RowButton"), Padding = new Thickness(6, 7, 6, 7), ToolTip = "Edit" };
            var asset = a;
            b.Click += (_, _) => AssetEditor.Edit(asset);
            var row = new DockPanel();
            row.Children.Add(Ui.TypeTile(a.Type, 28).Also(t => { t.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(t, Dock.Left); }));
            if (a.AssetTag.Length > 0) row.Children.Add(Ui.Chip(a.AssetTag, Ic.Tag).Also(c => { c.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(c, Dock.Right); }));
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Ui.Text(a.Title, size: 13));
            text.Children.Add(Ui.Text(a.Type + " · " + a.Status + (a.Serial.Length > 0 ? " · " + a.Serial : ""), muted: true, size: 11.5));
            row.Children.Add(text);
            b.Content = row;
            panel.Children.Add(b);
        }
        return Ui.Card(panel, new Thickness(18, 16, 18, 12)).Also(c => { c.Width = 360; c.Margin = new Thickness(0, 0, 16, 16); c.VerticalAlignment = VerticalAlignment.Top; });
    }

    private static string Initials(string name, string email)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2) return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}";
        if (parts.Length == 1) return char.ToUpperInvariant(parts[0][0]).ToString();
        return email.Length > 0 ? char.ToUpperInvariant(email[0]).ToString() : "?";
    }
}
