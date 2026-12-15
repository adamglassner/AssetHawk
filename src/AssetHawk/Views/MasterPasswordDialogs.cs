using System.Windows;
using System.Windows.Controls;
using AssetHawk.Models;
using AssetHawk.Services;

namespace AssetHawk.Views;

/// <summary>Set or change the master password that protects recovery keys.</summary>
public sealed class SetMasterPasswordDialog : DialogShell
{
    private readonly PasswordBox _password = new(), _confirm = new();
    private readonly CheckBox _remember = new() { Content = "Remember on this PC (unlock automatically for my Windows account)", Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _strength = Ui.Text("", muted: true, size: 12);
    private readonly bool _change;

    public SetMasterPasswordDialog(bool change)
        : base(change ? "Change master password" : "Set a master password",
               change ? "Every recovery key is encrypted again with the new password." : "Anyone with this password can open the recovery keys in this asset list, on any PC. Share it only with other admins.",
               allowDelete: false, change ? "Change password" : "Set password", width: 500)
    {
        _change = change;
        HeaderGlyph = Ic.ShieldLock;
        System.Windows.Automation.AutomationProperties.SetName(_password, "Master password");
        System.Windows.Automation.AutomationProperties.SetName(_confirm, "Type it again");
        AddField(change ? "New master password" : "Master password", _password, hint: "At least 10 characters. A few random words work well.");
        Body.Children.Add(_strength.Also(t => t.Margin = new Thickness(0, -8, 0, 12)));
        AddField("Type it again", _confirm);
        _remember.IsChecked = AssetStore.IsRemembered || !change;
        Body.Children.Add(_remember);
        Body.Children.Add(Ui.Wrap("There's no way to recover the keys if the password is lost, so keep it in your password manager.", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 4, 0, 8)));
        _password.PasswordChanged += (_, _) => _strength.Text = Strength(_password.Password);
        Loaded += (_, _) => _password.Focus();
    }

    /// <summary>A rough hint while typing: "Weak", "OK", "Strong".</summary>
    public static string Strength(string pw)
    {
        if (pw.Length == 0) return "";
        int kinds = new[] { pw.Any(char.IsLower), pw.Any(char.IsUpper), pw.Any(char.IsDigit), pw.Any(c => !char.IsLetterOrDigit(c)) }.Count(x => x);
        if (pw.Length < 10) return "Too short";
        if (pw.Length >= 16 || (pw.Length >= 12 && kinds >= 3)) return "Strong";
        return kinds >= 2 ? "OK" : "Weak: add more characters";
    }

    /// <summary>Returns an error, or null when the password can be used. Also used by the self-test.</summary>
    public static string? Check(string password, string confirm)
    {
        if (password.Length < 10) return "Use at least 10 characters.";
        if (password != confirm) return "The two passwords don't match.";
        if (password.Trim() != password) return "The password can't start or end with a space.";
        return null;
    }

    protected override string? TrySave()
    {
        if (Check(_password.Password, _confirm.Password) is string error) return error;
        bool remember = _remember.IsChecked == true;
        if (_change) AssetStore.ChangeMasterPassword(_password.Password, remember);
        else AssetStore.SetMasterPassword(_password.Password, remember);
        return null;
    }
}

/// <summary>Asks for the master password to read the recovery keys.</summary>
public sealed class UnlockKeysDialog : DialogShell
{
    private readonly PasswordBox _password = new();
    private readonly CheckBox _remember = new() { Content = "Remember on this PC", Margin = new Thickness(0, 0, 0, 8) };
    private int _attempts;

    private readonly bool _apply;

    /// <param name="apply">False to only check the password against the master password now in place (connecting to a
    /// server), without reading or saving the asset list.</param>
    public UnlockKeysDialog(bool apply = true, string? subtitle = null)
        : base("Unlock recovery keys", subtitle ?? "Enter the master password for this asset list.", allowDelete: false, "Unlock", width: 460)
    {
        _apply = apply;
        HeaderGlyph = Ic.Unlock;
        System.Windows.Automation.AutomationProperties.SetName(_password, "Master password");
        AddField("Master password", _password);
        _remember.ToolTip = "Unlocks automatically next time for your Windows account. Lock the keys in Settings to stop that.";
        if (apply) Body.Children.Add(_remember);
        Loaded += (_, _) => _password.Focus();
    }

    protected override string? TrySave() => _password.Password.Length == 0 ? "Enter the master password." : null;

    protected override Task<string?>? SaveAsync()
    {
        string pw = _password.Password;
        bool remember = _remember.IsChecked == true;
        return Task.Run(async () =>
        {
            bool ok = KeyProtector.Unlock(pw);
            if (!ok)
            {
                _attempts++;
                if (_attempts > 2) await Task.Delay(Math.Min(10, _attempts) * 400); // slow down guessing
                return "That password isn't right.";
            }
            if (_apply) Application.Current.Dispatcher.Invoke(() => AssetStore.Unlocked(remember));
            return (string?)null;
        });
    }
}

public static class KeyVaultUi
{
    /// <summary>True when recovery keys can be read and saved now; asks for the master password if they're locked.</summary>
    public static bool EnsureUnlocked()
    {
        if (!KeyProtector.IsLocked) return true;
        if (SelfTest.IsRunning || Screenshots.IsRunning) return false;
        return new UnlockKeysDialog().ShowDialog() == true && !KeyProtector.IsLocked;
    }
}
