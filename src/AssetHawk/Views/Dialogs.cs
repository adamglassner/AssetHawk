using System.Windows;
using System.Windows.Controls;
using AssetHawk.Models;
using AssetHawk.Services;

namespace AssetHawk.Views;

/// <summary>"Are you sure?" for deleting things. Red badge.</summary>
public sealed class ConfirmDialog : DialogShell
{
    public ConfirmDialog(string title, string message, string confirmText, bool danger = true)
        : base(title, "", allowDelete: false, confirmText, width: 460)
    {
        if (danger) UseDangerTone();
        Body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 21, Margin = new Thickness(0, 0, 0, 10) });
    }

    protected override string? TrySave() => null;
}

/// <summary>A message with a single OK button.</summary>
public sealed class InfoDialog : DialogShell
{
    public InfoDialog(string title, string message, string glyph)
        : base(title, "", allowDelete: false, "OK", width: 480)
    {
        HeaderGlyph = glyph;
        HideCancel();
        Body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 21, Margin = new Thickness(0, 0, 0, 10) });
    }

    protected override string? TrySave() => null;
}

/// <summary>Shortcuts for the dialogs used around the app. The self-test never shows dialogs.</summary>
public static class Prompts
{
    public static bool Confirm(string title, string message, string confirmText, bool danger = true) =>
        SelfTest.IsRunning || Screenshots.IsRunning || new ConfirmDialog(title, message, confirmText, danger).ShowDialog() == true;

    public static void Info(string title, string message, string glyph)
    {
        if (SelfTest.IsRunning || Screenshots.IsRunning) return;
        new InfoDialog(title, message, glyph).ShowDialog();
    }
}
