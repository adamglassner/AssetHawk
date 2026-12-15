using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AssetHawk.Models;
using AssetHawk.Services;
using AssetHawk.Views;

namespace AssetHawk;

public partial class MainWindow : Window
{
    public static MainWindow? Instance { get; private set; }

    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(2.8) };

    public MainWindow()
    {
        InitializeComponent();
        Instance = this;
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); HideToast(); };

        NavList.ItemsSource = Modules.Sidebar;

        App.ThemeChanged += OnThemeChanged;
        AssetStore.Changed += OnAssetsChanged;
        SyncService.StatusChanged += OnAssetsChanged;
        SourceInitialized += (_, _) => SystemTheme.ApplyTitleBar(this, App.IsDark);
        UpdateThemeButton();
        UpdateStorageCard();
        RestorePlacement();

        Loaded += async (_, _) =>
        {
            if (SelfTest.IsRunning) { Application.Current.Shutdown(await SelfTest.RunAsync(this)); return; }
            if (Screenshots.IsRunning) { Application.Current.Shutdown(await Screenshots.RunAsync(this)); return; }
        };

        // CSV files dropped anywhere on the window are imported.
        AllowDrop = true;
        Drop += (_, e) =>
        {
            if (e.Handled || e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
            foreach (var f in files.Where(f => Path.GetExtension(f).Equals(".csv", StringComparison.OrdinalIgnoreCase))) ImportExportView.ImportFile(f);
            e.Handled = true;
        };

        GoTo(App.StartPage ?? "home");
    }

    // ----- Navigation -----

    private string? _currentKey;
    private bool _selecting;

    public string? CurrentKey => _currentKey;

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_selecting) return; // GoTo is choosing the page itself
        if (sender is FrameworkElement { DataContext: ModuleInfo module } && module.Key != _currentKey)
            Show(module);
    }

    /// <summary>Selects a sidebar section (or Settings) by key. <paramref name="force"/> rebuilds the page even if it's showing.</summary>
    public void GoTo(string key, bool force = false)
    {
        var module = Modules.Find(key) ?? Modules.Home;
        _selecting = true;
        try
        {
            if (module == Modules.Settings)
                foreach (var m in Modules.Sidebar) m.IsSelected = false;
            else
                module.IsSelected = true;
        }
        finally { _selecting = false; }
        if (force || _currentKey != module.Key) Show(module);
    }

    private void Show(ModuleInfo module)
    {
        _currentKey = module.Key;
        FrameworkElement page = module.Key switch
        {
            "assets" => new AssetsView(),
            "people" => new PeopleView(),
            "import" => new ImportExportView(),
            "settings" => new SettingsView(),
            _ => new HomeView(),
        };
        SetPage(page);
    }

    public object? CurrentPage => PageHost.Content is ScrollViewer { Content: ContentControl { Content: var inner } } ? inner : PageHost.Content;

    private void SetPage(FrameworkElement page)
    {
        var host = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(40, 32, 40, 36),
            Focusable = false,
            Content = new ContentControl { MaxWidth = 1280, Content = page, Focusable = false },
        };
        PageHost.Content = host;
        if (SelfTest.IsRunning || Screenshots.IsRunning) return;

        // A short fade-and-rise so page changes feel smooth.
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        host.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        PageShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
    }

    private void OnAssetsChanged(object? sender, EventArgs e) => UpdateStorageCard();

    private void UpdateKeysButton()
    {
        KeysButton.Visibility = KeyProtector.HasMasterPassword ? Visibility.Visible : Visibility.Collapsed;
        bool locked = KeyProtector.IsLocked;
        KeysGlyph.Text = locked ? Ic.Lock : Ic.Unlock;
        KeysLabel.Text = locked ? "Unlock keys" : "Lock keys";
        KeysButton.ToolTip = locked ? "Recovery keys are locked. Enter the master password to read them." : "Recovery keys are unlocked. Click to lock them.";
    }

    private void Keys_Click(object sender, RoutedEventArgs e)
    {
        if (KeyProtector.IsLocked)
        {
            if (KeyVaultUi.EnsureUnlocked()) Toaster.Show("Recovery keys unlocked.");
        }
        else
        {
            AssetStore.Lock();
            Toaster.Show("Recovery keys locked.");
        }
        if (CurrentPage is SettingsView) GoTo("settings", force: true);
    }

    private void UpdateStorageCard()
    {
        UpdateKeysButton();
        int n = AssetStore.Assets.Count;
        string count = $"{n} {(n == 1 ? "asset" : "assets")}";
        if (SyncService.Connected)
        {
            bool problem = SyncService.LastError != null;
            StorageGlyph.Text = problem ? Ic.CloudOff : Ic.CloudSync;
            StorageTitle.Text = problem ? "Can't reach the server" : SyncService.Busy ? "Syncing…" : "Synced with server";
            StorageDetail.Text = problem ? $"{count} · changes are kept on this PC" : $"{count} · {(App.Settings.LastSync is DateTime t ? HomeView.When(t) : "")}";
            StorageDetail.ToolTip = SyncService.LastError ?? $"{App.Settings.ServerUrl} as {App.Settings.ServerUser}";
        }
        else
        {
            StorageGlyph.Text = Ic.HardDrive;
            StorageTitle.Text = "Saved on this PC";
            StorageDetail.Text = $"{count} · {Path.GetFileName(AssetStore.DataFile)}";
            StorageDetail.ToolTip = AssetStore.DataFile;
        }
    }

    // ----- Sidebar buttons and shortcuts -----

    private void NewAsset_Click(object sender, RoutedEventArgs e) => AssetEditor.New();

    private void Search_Click(object sender, MouseButtonEventArgs e) => FocusSearch();

    private void FocusSearch()
    {
        if (CurrentPage is not AssetsView) GoTo("assets");
        if (CurrentPage is AssetsView v) Dispatcher.BeginInvoke(new Action(v.FocusSearch), DispatcherPriority.Input);
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => GoTo("settings");
    private void Theme_Click(object sender, RoutedEventArgs e) => App.SetThemePreference(App.IsDark ? AppTheme.Light : AppTheme.Dark);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.N: AssetEditor.New(); e.Handled = true; break;
                case Key.F: FocusSearch(); e.Handled = true; break;
                case Key.E: ImportExportView.ExportAll(); e.Handled = true; break;
                case Key.I: ImportExportView.ImportWithPicker(); e.Handled = true; break;
                case Key.OemComma: GoTo("settings"); e.Handled = true; break;
            }
        }
        base.OnPreviewKeyDown(e);
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        UpdateThemeButton();
        SystemTheme.ApplyTitleBar(this, App.IsDark);
    }

    private void UpdateThemeButton()
    {
        // Sun when dark (click for light), moon when light (click for dark).
        ThemeGlyph.Text = App.IsDark ? Ic.Sun : Ic.Moon;
        ThemeLabel.Text = App.IsDark ? "Light mode" : "Dark mode";
        ThemeButton.ToolTip = App.IsDark ? "Switch to light mode" : "Switch to dark mode";
    }

    public void SetDimmed(bool on) => DimOverlay.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

    // ----- Toast -----

    public void ShowToast(string message)
    {
        ToastText.Text = message;
        Toast.Visibility = Visibility.Visible;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        ToastShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    public string ToastMessage => ToastText.Text;

    private void HideToast()
    {
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) => { if (Toast.Opacity == 0) Toast.Visibility = Visibility.Collapsed; };
        Toast.BeginAnimation(OpacityProperty, fade);
    }

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    // ----- Window placement -----

    private void RestorePlacement()
    {
        var s = App.Settings;
        if (s.WindowWidth is double w && s.WindowHeight is double h && s.WindowLeft is double l && s.WindowTop is double t)
        {
            // Only restore if it's still on screen
            if (l + 100 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth && t >= SystemParameters.VirtualScreenTop - 10 &&
                l + w > SystemParameters.VirtualScreenLeft + 100 && t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = l; Top = t; Width = Math.Max(w, MinWidth); Height = Math.Max(h, MinHeight);
            }
        }
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        var s = App.Settings;
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        s.WindowLeft = r.Left; s.WindowTop = r.Top; s.WindowWidth = r.Width; s.WindowHeight = r.Height;
        s.WindowMaximized = WindowState == WindowState.Maximized;
        s.Save();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        App.ThemeChanged -= OnThemeChanged;
        AssetStore.Changed -= OnAssetsChanged;
        SyncService.StatusChanged -= OnAssetsChanged;
        base.OnClosed(e);
        Application.Current.Shutdown();
    }
}
