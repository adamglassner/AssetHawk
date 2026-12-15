using System.Windows;
using System.Windows.Controls;
using AssetHawk.Models;
using AssetHawk.Services;
using AssetHawk.Sync;

namespace AssetHawk.Views;

/// <summary>Sign in to AssetHawk Server: address, username, password. Checks them before closing.</summary>
public sealed class ConnectDialog : DialogShell
{
    private readonly TextBox _url = new(), _user = new();
    private readonly PasswordBox _password = new();

    public (string Url, LoginResponse Login, SyncResponse Everything)? Result { get; private set; }

    public ConnectDialog()
        : base("Connect to AssetHawk Server", "Share one asset list with the other admins. This PC keeps its own copy, so AssetHawk still works when the server is off.",
               allowDelete: false, "Connect", width: 520)
    {
        HeaderGlyph = Ic.CloudSync;
        _url.Text = App.Settings.ServerUrl ?? "";
        _user.Text = App.Settings.ServerUser ?? "";
        System.Windows.Automation.AutomationProperties.SetName(_url, "Server address");
        System.Windows.Automation.AutomationProperties.SetName(_user, "Username");
        System.Windows.Automation.AutomationProperties.SetName(_password, "Password");
        AddField("Server address", _url, hint: $"The PC or server running AssetHawk Server, like assets-pc or 192.168.1.20 (port {Protocol.DefaultPort} is added for you).", required: true);
        AddField("Username", _user, required: true);
        AddField("Password", _password, hint: "Your account on the server (an admin creates it in the server's web panel).", required: true);
        Loaded += (_, _) => (_url.Text.Length == 0 ? (Control)_url : _user.Text.Length == 0 ? _user : _password).Focus();
    }

    protected override string? TrySave()
    {
        if (_url.Text.Trim().Length == 0) return "Enter the server's address.";
        if (_user.Text.Trim().Length == 0 || _password.Password.Length == 0) return "Enter your username and password.";
        return null;
    }

    protected override Task<string?>? SaveAsync() => Connect();

    private async Task<string?> Connect()
    {
        try
        {
            Result = await SyncService.SignInAsync(_url.Text, _user.Text, _password.Password);
            return null;
        }
        catch (SyncException ex) { return ex.Message; }
        catch (Exception ex) { return "Couldn't connect: " + ex.Message; }
    }
}

/// <summary>A choice between a few options, shown as cards.</summary>
public sealed class ChoiceDialog : DialogShell
{
    private readonly List<RadioButton> _options = [];
    public string? Choice { get; private set; }

    public ChoiceDialog(string title, string subtitle, string glyph, string saveText, params (string Value, string Title, string Text)[] options)
        : base(title, subtitle, allowDelete: false, saveText, width: 540)
    {
        HeaderGlyph = glyph;
        foreach (var (value, t, text) in options)
        {
            var content = new StackPanel();
            content.Children.Add(Ui.Text(t, weight: FontWeights.SemiBold));
            content.Children.Add(Ui.Wrap(text, muted: true, size: 12.5, lineHeight: 18).Also(x => x.Margin = new Thickness(0, 3, 0, 0)));
            var r = new RadioButton { Style = Ui.S("CardRadio"), Content = content, Tag = value, GroupName = "choice", IsChecked = _options.Count == 0 };
            _options.Add(r);
            Body.Children.Add(r);
        }
    }

    protected override string? TrySave()
    {
        Choice = _options.FirstOrDefault(o => o.IsChecked == true)?.Tag as string;
        return Choice == null ? "Pick one." : null;
    }
}

/// <summary>Connecting, the first-time choice, and the view-only guard.</summary>
public static class ServerUi
{
    /// <summary>False (and says why) when the server account is view-only.</summary>
    public static bool CanChange()
    {
        if (!SyncService.ReadOnly) return true;
        Prompts.Info("View-only access", "Your account on AssetHawk Server is view-only, so you can look at the asset list but not change it. Ask an admin to change your access in the server's web panel.", Ic.Lock);
        return false;
    }

    public static async Task ConnectAsync()
    {
        var dlg = new ConnectDialog();
        if (dlg.ShowDialog() != true || dlg.Result is not { } result) return;
        var (url, login, all) = result;

        bool serverEmpty = !all.Records.Any(r => !r.Deleted);
        bool serverVault = all.Records.Any(r => r.Kind == Protocol.KindVault && !r.Deleted);
        int serverAssets = all.Records.Count(r => r.Kind == Protocol.KindAsset && !r.Deleted);
        int mine = AssetStore.Assets.Count;
        bool myKeys = AssetStore.Assets.Any(a => a.HasRecoveryKey);

        async Task Abort() { App.Settings.ServerToken = KeyProtector.RememberKey(System.Text.Encoding.UTF8.GetBytes(login.Token)); App.Settings.ServerUrl = url; await SyncService.DisconnectAsync(); }

        // ----- Empty server: this PC's list goes up -----
        if (serverEmpty && login.CanEdit)
        {
            if (myKeys && !KeyProtector.HasMasterPassword)
            {
                Prompts.Info("Set a master password first",
                    "Recovery keys on a server are always encrypted with a master password, so the other admins can read them and the server can't. Set one now; you'll share it with the other admins.", Ic.ShieldLock);
                if (new SetMasterPasswordDialog(change: false).ShowDialog() != true) { await Abort(); return; }
            }
            else if (myKeys && !KeyVaultUi.EnsureUnlocked()) { await Abort(); return; }
            SyncService.Finish(url, login);
            AssetStore.StartUpload(all.Cursor);
            await SyncService.SyncNowAsync();
            Toaster.Show(SyncService.LastError ?? $"Connected. Your {mine} {(mine == 1 ? "asset is" : "assets are")} now on the server.");
            return;
        }

        // ----- The server already has a list (or this account is view-only) -----
        string choice = "adopt";
        if (mine > 0 && login.CanEdit)
        {
            var pick = new ChoiceDialog("This server already has a list",
                $"The server has {serverAssets} {(serverAssets == 1 ? "asset" : "assets")}; this PC has {mine}.", Ic.CloudSync, "Continue",
                ("merge", "Add this PC's assets to the server's list", "Everything ends up in one shared list. Assets whose serial number is already on the server keep the server's version."),
                ("adopt", "Use the server's list", "This PC's list is replaced with the server's. A copy of it is saved next to it first, so nothing is lost."));
            if (pick.ShowDialog() != true) { await Abort(); return; }
            choice = pick.Choice ?? "adopt";
        }
        else if (mine > 0 && !Prompts.Confirm("Use the server's list?",
                     $"Your account on this server is view-only, so this PC will show the server's {serverAssets} assets instead of its own {mine}. A copy of this PC's list is saved next to it first.", "Use the server's list", danger: false))
        {
            await Abort();
            return;
        }

        if (choice == "adopt")
        {
            SyncService.Finish(url, login);
            string backup = AssetStore.AdoptServer(all);
            await SyncService.SyncNowAsync();
            Toaster.Show($"Connected. Showing the server's {serverAssets} assets." + (backup.Length > 0 ? " This PC's old list was saved as a backup." : ""));
            if (KeyProtector.IsLocked && AssetStore.Assets.Any(a => a.HasRecoveryKey)) KeyVaultUi.EnsureUnlocked();
            return;
        }

        // ----- Merge: this PC's keys have to be sealed with the server's master password -----
        if (myKeys && KeyProtector.IsLocked && !KeyVaultUi.EnsureUnlocked()
            && !Prompts.Confirm("Leave this PC's keys out?", "This PC's recovery keys are locked, so they can't be moved to the server. Add the assets without their keys?", "Add without keys", danger: false))
        {
            await Abort();
            return;
        }
        var localKeys = AssetStore.ReadableKeys();
        if (localKeys.Count > 0)
        {
            if (serverVault)
            {
                var vault = System.Text.Json.JsonSerializer.Deserialize<VaultInfo>(all.Records.First(r => r.Kind == Protocol.KindVault && !r.Deleted).Data!)!;
                KeyProtector.SetVault(vault);
                var unlock = new UnlockKeysDialog(apply: false, subtitle: "Enter the server's master password (ask the admin who set it). This PC's recovery keys are encrypted again with it.");
                if (unlock.ShowDialog() != true || KeyProtector.IsLocked)
                {
                    AssetStore.Load(); // back to this PC's own list and master password, untouched
                    await Abort();
                    return;
                }
            }
            else if (!KeyProtector.HasMasterPassword)
            {
                Prompts.Info("Set a master password first",
                    "Recovery keys on a server are always encrypted with a master password, so the other admins can read them and the server can't. Set one now; you'll share it with the other admins.", Ic.ShieldLock);
                if (new SetMasterPasswordDialog(change: false).ShowDialog() != true) { await Abort(); return; }
            }
        }
        SyncService.Finish(url, login);
        int added = AssetStore.MergeIntoServer(all, localKeys);
        await SyncService.SyncNowAsync();
        Toaster.Show(SyncService.LastError ?? $"Connected. Added {added} of this PC's assets to the server's list.");
    }
}
