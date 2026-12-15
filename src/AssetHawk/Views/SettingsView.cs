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

        // ----- Statuses -----
        root.Children.Add(Ui.Card(StatusesCard()).Also(c => c.Margin = new Thickness(0, 0, 0, 16)));

        // ----- AssetHawk Server -----
        root.Children.Add(Ui.Card(ServerCard()).Also(c => c.Margin = new Thickness(0, 0, 0, 16)));

        // ----- Recovery keys -----
        root.Children.Add(Ui.Card(KeysCard()).Also(c => c.Margin = new Thickness(0, 0, 0, 16)));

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

    private static void Reopen() => MainWindow.Instance?.GoTo("settings", force: true);

    private static StackPanel ServerCard()
    {
        var panel = new StackPanel();
        bool on = SyncService.Connected;
        var badge = !on ? Ui.Badge("Not connected", "Brush.TextMuted", "Brush.SurfaceAlt")
            : SyncService.LastError != null ? Ui.Badge("Can't sync", "Brush.Warn", "Brush.WarnSoft", Ic.Warning)
            : Ui.Badge(SyncService.ReadOnly ? "Connected · view only" : "Connected", "Brush.Positive", "Brush.PositiveSoft", Ic.CloudSync);
        panel.Children.Add(Ui.CardHeader(Ic.Server, "AssetHawk Server", badge));
        if (!on)
        {
            panel.Children.Add(Ui.Wrap("Optional. With AssetHawk Server, every admin works on one shared asset list: changes show up on the other PCs within seconds, " +
                                       "and each PC keeps its own copy, so AssetHawk still works when the server is off. Get the server from the Bytehawk Studio Launcher (Bytehawk Servers).",
                muted: true, lineHeight: 20));
            panel.Children.Add(Ui.MakeButton(Ic.CloudSync, "Connect…", true, async () => { await ServerUi.ConnectAsync(); Reopen(); })
                .Also(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 16, 0, 0); }));
            return panel;
        }
        var info = AssetStore.SyncInfo;
        panel.Children.Add(Ui.Wrap($"{App.Settings.ServerUrl} · signed in as {App.Settings.ServerUser}", lineHeight: 20));
        string last = App.Settings.LastSync is DateTime t ? HomeView.When(t) : "not yet";
        panel.Children.Add(Ui.Wrap($"Last synced: {last}" + (info.HasChanges ? $" · {info.Pending.Count + info.Deletes.Count} change(s) waiting to send" : ""), muted: true, size: 12.5)
            .Also(x => x.Margin = new Thickness(0, 4, 0, 0)));
        if (SyncService.LastError is string err)
            panel.Children.Add(Ui.Wrap(err, size: 12.5).Also(x => { x.Margin = new Thickness(0, 8, 0, 0); x.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Warn"); }));
        if (SyncService.ReadOnly)
            panel.Children.Add(Ui.Wrap("Your account is view-only: you can look at the shared list, but not change it.", muted: true, size: 12.5).Also(x => x.Margin = new Thickness(0, 8, 0, 0)));
        var buttons = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(Ui.MakeButton(Ic.Sync, "Sync now", true, async () => { await SyncService.SyncNowAsync(); Toaster.Show(SyncService.LastError ?? "Up to date."); Reopen(); }));
        buttons.Children.Add(Ui.MakeButton(Ic.Open, "Open web panel", false, () =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(App.Settings.ServerUrl!) { UseShellExecute = true }); } catch { }
        }).Also(b => b.Margin = new Thickness(10, 0, 0, 0)));
        buttons.Children.Add(Ui.MakeButton(Ic.PlugDisconnected, "Disconnect…", false, async () =>
        {
            string pending = info.HasChanges ? " Changes that haven't reached the server yet stay on this PC only." : "";
            if (!Prompts.Confirm("Disconnect from the server?", "This PC keeps its copy of the list and stops syncing. You can connect again any time." + pending, "Disconnect", danger: false)) return;
            await SyncService.DisconnectAsync();
            Toaster.Show("Disconnected. The list on this PC is yours to keep.");
            Reopen();
        }).Also(b => b.Margin = new Thickness(10, 0, 0, 0)));
        panel.Children.Add(buttons);
        return panel;
    }

    private static StackPanel KeysCard()
    {
        var panel = new StackPanel();
        bool master = KeyProtector.HasMasterPassword, locked = KeyProtector.IsLocked;
        var badge = !master ? Ui.Badge("This Windows account", "Brush.Accent", "Brush.AccentSoft", Ic.Person)
            : locked ? Ui.Badge("Locked", "Brush.Warn", "Brush.WarnSoft", Ic.Lock)
            : Ui.Badge(AssetStore.IsRemembered ? "Unlocked · remembered on this PC" : "Unlocked", "Brush.Positive", "Brush.PositiveSoft", Ic.Unlock);
        panel.Children.Add(Ui.CardHeader(Ic.ShieldLock, "Recovery key protection", badge));
        panel.Children.Add(Ui.Wrap(!master
            ? "BitLocker and FileVault recovery keys are encrypted for your Windows account, so only you, on this PC, can read them. " +
              "Set a master password if other admins open this asset list too, or you use it on more than one PC: then anyone with the password can read the keys, on any PC."
            : "Recovery keys are encrypted with a master password. Anyone who has it can read them on any PC; without it they stay hidden. AssetHawk asks for it the first time you open a key.",
            muted: true, lineHeight: 20));

        int unreadable = AssetStore.Assets.Count(a => a.RecoveryKeyUnreadable && !a.RecoveryKeyLocked);
        if (unreadable > 0)
            panel.Children.Add(Ui.Wrap($"{unreadable} {(unreadable == 1 ? "key was" : "keys were")} saved by another Windows account or PC and can't be read here. " +
                                       "Open AssetHawk as that account and unlock with the master password there to move them over, or type the keys again.", size: 12)
                .Also(t => { t.Margin = new Thickness(0, 10, 0, 0); t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Warn"); }));

        var buttons = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
        void Add(Button b) { if (buttons.Children.Count > 0) b.Margin = new Thickness(10, 0, 0, 0); buttons.Children.Add(b); }
        if (!master)
        {
            Add(Ui.MakeButton(Ic.Key, "Set master password…", true, () =>
            {
                if (ServerUi.CanChange() && new SetMasterPasswordDialog(change: false).ShowDialog() == true)
                {
                    Toaster.Show("Master password set. Recovery keys are now encrypted with it.");
                    Reopen();
                }
            }));
        }
        else if (locked)
        {
            Add(Ui.MakeButton(Ic.Unlock, "Unlock…", true, () => { if (KeyVaultUi.EnsureUnlocked()) { Toaster.Show("Recovery keys unlocked."); Reopen(); } }));
        }
        else
        {
            Add(Ui.MakeButton(Ic.Lock, "Lock now", true, () => { AssetStore.Lock(); Toaster.Show("Recovery keys locked."); Reopen(); }));
            Add(Ui.MakeButton(Ic.Key, "Change master password…", false, () =>
            {
                if (!ServerUi.CanChange()) return;
                if (SyncService.Connected && !Prompts.Confirm("Change the master password for everyone?",
                        "The asset list is shared on AssetHawk Server, so the new password applies to every admin. They'll be asked for it the next time they open a recovery key.", "Change it", danger: false)) return;
                if (new SetMasterPasswordDialog(change: true).ShowDialog() == true) { Toaster.Show("Master password changed."); Reopen(); }
            }));
            if (!SyncService.Connected) Add(Ui.MakeButton(Ic.Delete, "Remove master password…", false, () =>
            {
                if (!Prompts.Confirm("Remove the master password?",
                        "Recovery keys will be encrypted for your Windows account instead, so only you, on this PC, can read them. Other admins and PCs won't be able to open them any more.",
                        "Remove password")) return;
                AssetStore.RemoveMasterPassword();
                Toaster.Show("Master password removed. Keys are encrypted for your Windows account.");
                Reopen();
            }));
        }
        panel.Children.Add(buttons);
        return panel;
    }

    private static StackPanel StatusesCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(Ui.CardHeader(Ic.Flag, "Statuses"));
        panel.Children.Add(Ui.Wrap("Every asset has a status. These come with AssetHawk:", muted: true));
        var builtIn = new WrapPanel { Margin = new Thickness(0, 10, 0, 6) };
        foreach (var st in AssetStatuses.BuiltIn)
        {
            var (fg, bg) = AssetStatuses.Colors(st);
            builtIn.Children.Add(Ui.Badge(st, fg, bg).Also(b => b.Margin = new Thickness(0, 0, 8, 8)));
        }
        panel.Children.Add(builtIn);

        panel.Children.Add(Ui.Wrap(AssetStatuses.Custom.Count == 0 ? "Your own statuses (none yet):" : "Your own statuses:", muted: true));
        var custom = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var st in AssetStatuses.Custom.ToList())
        {
            int count = AssetStore.CountWithStatus(st);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            var rename = Ui.MakeButton(Ic.Pencil, "Rename", false, () =>
            {
                string old = st;
                if (ServerUi.CanChange() && new TextPromptDialog("Rename status", "Status name", old, "Rename", name => AssetStore.RenameStatus(old, name)).ShowDialog() == true) Reopen();
            });
            var remove = Ui.MakeButton(Ic.Delete, "Remove", false, () =>
            {
                string msg = count == 0
                    ? $"\u201C{st}\u201D will be removed from your statuses."
                    : $"{count} {(count == 1 ? "asset has" : "assets have")} the status \u201C{st}\u201D. {(count == 1 ? "It" : "They")} will be set to {AssetStatuses.InStock.ToLowerInvariant()}.";
                if (!ServerUi.CanChange() || !Prompts.Confirm("Remove status?", msg, "Remove")) return;
                AssetStore.RemoveStatus(st, AssetStatuses.InStock);
                Reopen();
            }).Also(b => b.Margin = new Thickness(8, 0, 0, 0));
            buttons.Children.Add(rename);
            buttons.Children.Add(remove);
            DockPanel.SetDock(buttons, Dock.Right);
            row.Children.Add(buttons);
            row.Children.Add(Ui.Badge(st, "Brush.Code", "Brush.SurfaceAlt"));
            row.Children.Add(Ui.Text($"{count} {(count == 1 ? "asset" : "assets")}", muted: true, size: 12).Also(t => t.Margin = new Thickness(10, 0, 0, 0)));
            custom.Children.Add(row);
        }
        panel.Children.Add(custom);

        var add = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var box = new TextBox { MaxLength = 40, Width = 260 };
        System.Windows.Automation.AutomationProperties.SetName(box, "New status name");
        var error = Ui.Text("", size: 12, brushKey: "Brush.Danger").Also(t => t.Margin = new Thickness(12, 0, 0, 0));
        void AddIt()
        {
            if (!ServerUi.CanChange()) return;
            if (AssetStore.AddStatus(box.Text) is string err) { error.Text = err; return; }
            Toaster.Show($"Added the status \u201C{box.Text.Trim()}\u201D.");
            Reopen();
        }
        box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { AddIt(); e.Handled = true; } };
        var addButton = Ui.MakeButton(Ic.Add, "Add status", true, AddIt).Also(b => b.Margin = new Thickness(10, 0, 0, 0));
        DockPanel.SetDock(box, Dock.Left);
        DockPanel.SetDock(addButton, Dock.Left);
        add.Children.Add(box);
        add.Children.Add(addButton);
        add.Children.Add(error);
        panel.Children.Add(add);
        panel.Children.Add(Ui.Wrap("Examples: Loaner, Awaiting pickup, To be wiped. Statuses are saved with your asset list.", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 10, 0, 0)));
        return panel;
    }
}
