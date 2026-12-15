using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AssetHawk.Models;
using AssetHawk.Views;

namespace AssetHawk.Services;

/// <summary>
/// <c>AssetHawk.exe --screenshots &lt;folder&gt;</c>: captures every page and the asset editor (laptop and phone) in light
/// and dark mode as PNGs, using the sample assets, then exits. Used by CI.
/// </summary>
public static class Screenshots
{
    public static string? OutputFolder { get; set; }
    public static bool IsRunning => OutputFolder != null;

    private const double Width = 1400, Height = 900, Scale = 1.25;
    private static int _failures;

    public static async Task<int> RunAsync(MainWindow window)
    {
        Directory.CreateDirectory(OutputFolder!);
        window.WindowState = WindowState.Normal;
        window.Left = 0; window.Top = 0;
        window.Width = Width; window.Height = Height;
        await SelfTest.Idle();

        int n = 1;
        foreach (var mode in new[] { AppTheme.Light, AppTheme.Dark })
        {
            App.ApplyTheme(mode);
            string m = mode.ToLowerInvariant();

            foreach (var module in Modules.All)
            {
                window.GoTo(module.Key, force: true);
                await Capture((FrameworkElement)window.Content, $"{n++:00}-{module.Key}-{m}");
            }

            AssetsView.PresetFilter(AssetTypes.Laptop);
            window.GoTo("assets", force: true);
            await Capture((FrameworkElement)window.Content, $"{n++:00}-assets-laptops-{m}");
            AssetsView.PresetFilter("all");

            foreach (var asset in new[] { AssetStore.Assets.First(a => a.IsLaptop), AssetStore.Assets.First(a => a.Type == AssetTypes.Phone) })
            {
                var dlg = new AssetEditor(asset);
                try
                {
                    dlg.Show();
                    await Capture(dlg.Card, $"{n++:00}-editor-{asset.Type.ToLowerInvariant()}-{m}");
                }
                finally { dlg.Close(); }
            }
        }
        return _failures;
    }

    private static async Task Capture(FrameworkElement root, string name)
    {
        try
        {
            await SelfTest.Idle();
            await Task.Delay(150);
            await SelfTest.Idle();
            var bmp = new RenderTargetBitmap((int)(root.ActualWidth * Scale), (int)(root.ActualHeight * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
            bmp.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using var file = File.Create(Path.Combine(OutputFolder!, name + ".png"));
            png.Save(file);
        }
        catch (Exception ex)
        {
            _failures++;
            File.WriteAllText(Path.Combine(OutputFolder!, name + ".error.txt"), ex.ToString());
        }
    }
}
