using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using AssetHawk.Models;
using AssetHawk.Services;

namespace AssetHawk.Views;

public sealed class SettingsView : UserControl
{
    public SettingsView()
    {
        var root = new StackPanel { MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left };
        root.Children.Add(Ui.PageHeader("Settings", "How AssetHawk looks and where it keeps your asset list."));

        // ----- Appearance -----
        var look = new StackPanel();
        look.Children.Add(Ui.CardHeader(Ic.Sun, "Appearance"));
        look.Children.Add(Ui.ChipRow([(AppTheme.System, "Match Windows"), (AppTheme.Light, "Light"), (AppTheme.Dark, "Dark")], App.Settings.Theme, App.SetThemePreference));
        root.Children.Add(Ui.Card(look).Also(c => c.Margin = new Thickness(0, 0, 0, 16)));

        // ----- Data -----
        var data = new StackPanel();
        data.Children.Add(Ui.CardHeader(Ic.Database, "Your asset list"));
        data.Children.Add(Ui.Wrap("Everything is saved on this PC as you go, in one file. The previous version is kept next to it as a .bak file.", muted: true, lineHeight: 20));
        var path = new TextBox { Text = AssetStore.DataFile, IsReadOnly = true, Margin = new Thickness(0, 12, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(path, "Data file");
        data.Children.Add(path);
        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(Ui.MakeButton(Ic.FolderOpen, "Show in folder", false, () =>
        {
            try { Process.Start("explorer.exe", $"/select,\"{AssetStore.DataFile}\""); }
            catch (Exception ex) { Toaster.Show("Couldn't open the folder: " + ex.Message); }
        }));
        buttons.Children.Add(Ui.MakeButton(Ic.Folder, "Change location…", false, () =>
        {
            var dlg = new SaveFileDialog
            {
                Title = "Keep the asset list in…",
                Filter = "AssetHawk list (*.json)|*.json",
                FileName = "assets.json",
                OverwritePrompt = false,
                InitialDirectory = Path.GetDirectoryName(AssetStore.DataFile),
            };
            if (dlg.ShowDialog() != true || dlg.FileName == AssetStore.DataFile) return;
            bool exists = File.Exists(dlg.FileName);
            if (exists && !Prompts.Confirm("Use that file?", $"{dlg.FileName} already exists. AssetHawk will open the assets in it (your current list stays where it is).", "Use it", danger: false)) return;
            AssetStore.UseFile(dlg.FileName);
            path.Text = AssetStore.DataFile;
            Toaster.Show(exists ? "Opened the asset list in the new location." : "Your asset list is now saved in the new location.");
        }).Also(b => b.Margin = new Thickness(10, 0, 0, 0)));
        if (!string.IsNullOrEmpty(App.Settings.DataFile))
            buttons.Children.Add(Ui.MakeButton(Ic.Undo, "Back to the default location", false, () =>
            {
                AssetStore.UseFile(null);
                path.Text = AssetStore.DataFile;
                Toaster.Show("Using the default location again.");
            }).Also(b => b.Margin = new Thickness(10, 0, 0, 0)));
        data.Children.Add(buttons);
        data.Children.Add(Ui.Wrap("Tip: pick a folder on a network share or a synced drive (OneDrive, a NAS) to keep a copy somewhere else. Only one person should edit the list at a time.", muted: true, size: 12)
            .Also(t => t.Margin = new Thickness(0, 12, 0, 0)));
        root.Children.Add(Ui.Card(data).Also(c => c.Margin = new Thickness(0, 0, 0, 16)));

        // ----- Shortcuts -----
        var keys = new StackPanel();
        keys.Children.Add(Ui.CardHeader(Ic.Keyboard, "Keyboard shortcuts"));
        foreach (var (k, what) in new[] { ("Ctrl+N", "New asset"), ("Ctrl+F", "Search assets"), ("Ctrl+E", "Export CSV"), ("Ctrl+I", "Import CSV"), ("Delete", "Delete the focused asset row"), ("Ctrl+Enter", "Save in a dialog") })
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(Ui.Chip(k).Also(c => { c.Width = 110; DockPanel.SetDock(c, Dock.Left); }));
            row.Children.Add(Ui.Text(what).Also(t => t.Margin = new Thickness(12, 0, 0, 0)));
            keys.Children.Add(row);
        }
        root.Children.Add(Ui.Card(keys).Also(c => c.Margin = new Thickness(0, 0, 0, 16)));

        // ----- About -----
        var about = new DockPanel();
        var img = new System.Windows.Controls.Image
        {
            Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/assethawk.png")),
            Width = 56, Height = 56, Margin = new Thickness(0, 0, 16, 0),
        };
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(img, System.Windows.Media.BitmapScalingMode.HighQuality);
        DockPanel.SetDock(img, Dock.Left);
        about.Children.Add(img);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Text("AssetHawk " + App.VersionText, size: 16, weight: FontWeights.Bold));
        text.Children.Add(Ui.Text("A lightweight asset manager · © 2026 Bytehawk Studio", muted: true).Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        about.Children.Add(text);
        root.Children.Add(Ui.Card(about));

        Content = root;
    }
}
