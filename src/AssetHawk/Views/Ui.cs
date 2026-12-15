using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AssetHawk.Models;

namespace AssetHawk.Views;

/// <summary>Small builders for UI created from code. All colors follow the theme through resource references.</summary>
public static class Ui
{
    public static Style S(string key) => (Style)Application.Current.FindResource(key);

    public static TextBlock Text(string text, bool muted = false, double size = 13.5, FontWeight? weight = null, string? brushKey = null)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, brushKey ?? (muted ? "Brush.TextMuted" : "Brush.Text"));
        return tb;
    }

    public static TextBlock Wrap(string text, bool muted = false, double size = 13.5, double lineHeight = 0)
    {
        var tb = Text(text, muted, size);
        tb.TextWrapping = TextWrapping.Wrap;
        tb.TextTrimming = TextTrimming.None;
        if (lineHeight > 0) tb.LineHeight = lineHeight;
        return tb;
    }

    public static TextBlock Icon(string glyph, double size = 16, string? brushKey = null, bool filled = false)
    {
        var tb = new TextBlock { Text = glyph, FontSize = size, Style = S("Icon") };
        if (filled) tb.SetResourceReference(TextBlock.FontFamilyProperty, "IconFontFilled");
        if (brushKey != null) tb.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        return tb;
    }

    /// <summary>A rounded tile with the asset type's icon.</summary>
    public static Border TypeTile(string type, double size = 38)
    {
        var tile = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.28),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Icon(AssetTypes.Glyph(type), size * 0.46, "Brush.Accent").Also(i => { i.HorizontalAlignment = HorizontalAlignment.Center; i.VerticalAlignment = VerticalAlignment.Center; }),
        };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        return tile;
    }

    /// <summary>A soft rounded label.</summary>
    public static Border Chip(string text, string? glyph = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (glyph != null) row.Children.Add(Icon(glyph, 11, "Brush.TextMuted").Also(i => i.Margin = new Thickness(0, 0, 5, 0)));
        row.Children.Add(Text(text, size: 12));
        var chip = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 3, 10, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = row,
        };
        chip.SetResourceReference(Border.BackgroundProperty, "Brush.SurfaceAlt");
        return chip;
    }

    /// <summary>A button with an icon and text that runs <paramref name="click"/>.</summary>
    public static Button MakeButton(string glyph, string text, bool primary, Action click)
    {
        var b = new Button { Style = S(primary ? "PrimaryButton" : "GhostButton") };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Icon(glyph, 14).Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
        row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        b.Content = row;
        System.Windows.Automation.AutomationProperties.SetName(b, text.TrimEnd('…'));
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A menu item's header with an icon in front.</summary>
    public static StackPanel MenuHeader(string glyph, string text)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Icon(glyph, 14, "Brush.Accent").Also(i => { i.Width = 24; }));
        sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return sp;
    }

    /// <summary>A small colored badge ("Laptop", "Unassigned").</summary>
    public static Border Badge(string text, string fgKey, string bgKey, string? glyph = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (glyph != null) row.Children.Add(Icon(glyph, 11, fgKey).Also(i => i.Margin = new Thickness(0, 0, 5, 0)));
        row.Children.Add(Text(text, size: 11.5, weight: FontWeights.SemiBold, brushKey: fgKey));
        var b = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2, 9, 3), Child = row, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        b.SetResourceReference(Border.BackgroundProperty, bgKey);
        return b;
    }

    public static Border Card(UIElement child, Thickness? padding = null)
    {
        var c = new Border { Style = S("Card"), Child = child };
        if (padding is Thickness p) c.Padding = p;
        return c;
    }

    /// <summary>Card heading with something optional on the right.</summary>
    public static DockPanel CardHeader(string glyph, string title, UIElement? right = null)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        if (right != null) { DockPanel.SetDock(right, Dock.Right); dock.Children.Add(right); }
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(Icon(glyph, 16, "Brush.Accent").Also(i => i.Margin = new Thickness(0, 0, 9, 0)));
        left.Children.Add(new TextBlock { Text = title, Style = S("CardTitle"), VerticalAlignment = VerticalAlignment.Center });
        dock.Children.Add(left);
        return dock;
    }

    /// <summary>Page title with a subtitle and buttons on the right.</summary>
    public static DockPanel PageHeader(string title, string subtitle, params UIElement[] actions)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        if (actions.Length > 0)
        {
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var a in actions)
            {
                if (a is FrameworkElement fe && right.Children.Count > 0) fe.Margin = new Thickness(10, 0, 0, 0);
                right.Children.Add(a);
            }
            DockPanel.SetDock(right, Dock.Right);
            dock.Children.Add(right);
        }
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = title, Style = S("PageTitle") });
        titles.Children.Add(Wrap(subtitle, muted: true).Also(t => t.Margin = new Thickness(0, 4, 0, 0)));
        dock.Children.Add(titles);
        return dock;
    }

    /// <summary>A thin rounded progress bar (0 to 100).</summary>
    public static FrameworkElement Progress(double percent, double height = 6)
    {
        var grid = new Grid { Height = height };
        var track = new Border { CornerRadius = new CornerRadius(height / 2) };
        track.SetResourceReference(Border.BackgroundProperty, "Brush.Track");
        var fill = new Border { CornerRadius = new CornerRadius(height / 2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        fill.SetResourceReference(Border.BackgroundProperty, "Brush.Accent");
        grid.Children.Add(track);
        grid.Children.Add(fill);
        grid.SizeChanged += (_, _) => fill.Width = grid.ActualWidth * Math.Clamp(percent, 0, 100) / 100;
        return grid;
    }

    /// <summary>A real search box with a magnifier and placeholder text.</summary>
    public static Grid SearchBox(string placeholder, string text, Action<string> changed, out TextBox box, double width = double.NaN)
    {
        var grid = new Grid { Width = width };
        var input = new TextBox { Text = text, Padding = new Thickness(32, 7, 30, 7) };
        System.Windows.Automation.AutomationProperties.SetName(input, placeholder);
        var hint = Text(placeholder, muted: true).Also(t => { t.Margin = new Thickness(35, 0, 0, 0); t.IsHitTestVisible = false; });
        hint.Visibility = text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var clear = new Button { Style = S("BaseButton"), Padding = new Thickness(6), MinHeight = 26, MinWidth = 26, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 4, 0), Content = Icon(Ic.Dismiss, 10), ToolTip = "Clear", Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible, Focusable = false };
        clear.SetResourceReference(Control.ForegroundProperty, "Brush.TextMuted");
        clear.Click += (_, _) => { input.Clear(); input.Focus(); };
        input.TextChanged += (_, _) =>
        {
            hint.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = input.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            changed(input.Text);
        };
        input.KeyDown += (_, e) => { if (e.Key == Key.Escape && input.Text.Length > 0) { input.Clear(); e.Handled = true; } };
        grid.Children.Add(input);
        grid.Children.Add(Icon(Ic.Search, 14, "Brush.TextMuted").Also(i => { i.HorizontalAlignment = HorizontalAlignment.Left; i.Margin = new Thickness(12, 0, 0, 0); i.IsHitTestVisible = false; }));
        grid.Children.Add(hint);
        grid.Children.Add(clear);
        box = input;
        return grid;
    }

    /// <summary>A row of pill filters. <paramref name="picked"/> runs with the chosen value.</summary>
    public static WrapPanel ChipRow(IEnumerable<(string Value, string Label)> options, string selected, Action<string> picked)
    {
        var wrap = new WrapPanel();
        string group = Guid.NewGuid().ToString("N");
        foreach (var (value, label) in options)
        {
            var r = new RadioButton { Content = label, Tag = value, GroupName = group, Style = S("ChipRadio"), IsChecked = value == selected };
            r.Checked += (_, _) => picked(value);
            wrap.Children.Add(r);
        }
        return wrap;
    }

    public static T At<T>(this T element, int column, int row = 0) where T : UIElement
    {
        Grid.SetColumn(element, column);
        Grid.SetRow(element, row);
        return element;
    }

    public static T Also<T>(this T element, Action<T> tweak)
    {
        tweak(element);
        return element;
    }

    /// <summary>Copies text to the clipboard (Windows sometimes has it locked for a moment).</summary>
    public static bool Copy(string text)
    {
        for (int i = 0; i < 5; i++)
        {
            try { Clipboard.SetText(text); return true; }
            catch (System.Runtime.InteropServices.COMException) { Thread.Sleep(40); }
        }
        return false;
    }
}
