namespace AssetHawk.Services;

/// <summary>The little message in the bottom right corner ("Asset saved.").</summary>
public static class Toaster
{
    public static void Show(string message) => MainWindow.Instance?.ShowToast(message);
}
