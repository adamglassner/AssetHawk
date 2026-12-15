using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using AssetHawk.Models;
using AssetHawk.Services;

namespace AssetHawk.Views;

/// <summary>CSV import and export.</summary>
public sealed class ImportExportView : UserControl
{
    public ImportExportView()
    {
        var root = new StackPanel();
        root.Children.Add(Ui.PageHeader("Import & export", "Move your asset list in and out as CSV, which Excel, Google Sheets and GridHawk all open."));

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        var import = new StackPanel();
        import.Children.Add(Ui.CardHeader(Ic.Import, "Import a CSV"));
        import.Children.Add(Ui.Wrap("Adds the rows in a CSV file to your assets. Columns are matched by name, so most exports work as they are: " +
                                    "“Serial number”, “S/N” and “Service tag” all count as Serial, “Memory” as RAM, “Processor” as CPU, “BitLocker recovery key” as Recovery key, and a single “Name” column is split into first and last name. New statuses become custom statuses.", muted: true, lineHeight: 20));
        import.Children.Add(Ui.Wrap("Rows whose serial number is already in AssetHawk are skipped, so importing the same file twice doesn't make duplicates.", muted: true, lineHeight: 20)
            .Also(t => t.Margin = new Thickness(0, 10, 0, 0)));
        var importButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) };
        importButtons.Children.Add(Ui.MakeButton(Ic.Import, "Choose CSV file…", true, ImportWithPicker));
        importButtons.Children.Add(Ui.MakeButton(Ic.Document, "Save a blank template…", false, SaveTemplate).Also(b => b.Margin = new Thickness(10, 0, 0, 0)));
        import.Children.Add(importButtons);
        grid.Children.Add(Ui.Card(import).At(0));

        var export = new StackPanel();
        export.Children.Add(Ui.CardHeader(Ic.Export, "Export to CSV"));
        int n = AssetStore.Assets.Count;
        export.Children.Add(Ui.Wrap($"Saves all {n} {(n == 1 ? "asset" : "assets")} to a CSV file, one row per asset, with these columns:", muted: true, lineHeight: 20));
        var cols = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var c in CsvAssets.Columns) cols.Children.Add(Ui.Chip(c).Also(ch => ch.Margin = new Thickness(0, 0, 6, 6)));
        export.Children.Add(cols);
        export.Children.Add(Ui.Wrap("RAM, CPU, Graphics, SSD and Asset tag are only filled in for laptops; Encryption and Recovery key ID for laptops and desktops.", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 6, 0, 0)));
        var keys = new CheckBox { Content = "Include BitLocker and FileVault recovery keys", Margin = new Thickness(0, 14, 0, 0) };
        keys.ToolTip = "Adds a Recovery key column in plain text. Keep that file somewhere safe and delete it when you're done.";
        export.Children.Add(keys);
        export.Children.Add(Ui.MakeButton(Ic.Export, "Export CSV…", true, () => ExportAll(keys.IsChecked == true)).Also(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 16, 0, 0); b.IsEnabled = n > 0; }));
        grid.Children.Add(Ui.Card(export).At(2));

        root.Children.Add(grid);
        Content = root;
    }

    private static string Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public static void ExportAll() => ExportAll(false);

    public static void ExportAll(bool includeKeys)
    {
        if (AssetStore.Assets.Count == 0) { Toaster.Show("There's nothing to export yet."); return; }
        if (includeKeys && AssetStore.Assets.Any(a => a.RecoveryKeyLocked) && !KeyVaultUi.EnsureUnlocked()) return;
        int keyCount = AssetStore.Assets.Count(a => a.RecoveryKey.Length > 0);
        if (includeKeys && keyCount > 0 && !Prompts.Confirm("Export recovery keys?",
                $"The CSV will contain {keyCount} recovery {(keyCount == 1 ? "key" : "keys")} in plain text. Anyone with the file can unlock those drives, so keep it somewhere safe and delete it when you're done.",
                "Export with keys")) return;
        var dlg = new SaveFileDialog
        {
            Title = "Export assets",
            Filter = "CSV file (*.csv)|*.csv",
            FileName = $"AssetHawk assets {DateTime.Today:yyyy-MM-dd}.csv",
            InitialDirectory = Desktop,
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            CsvAssets.ExportFile(dlg.FileName, AssetStore.Assets.OrderBy(a => a.LastName).ThenBy(a => a.FirstName).ThenBy(a => a.Title), includeKeys);
            Toaster.Show($"Exported {AssetStore.Assets.Count} assets to {Path.GetFileName(dlg.FileName)}.");
        }
        catch (Exception ex)
        {
            Prompts.Info("Couldn't export", ex.Message, Ic.Warning);
        }
    }

    private static void SaveTemplate()
    {
        var dlg = new SaveFileDialog { Title = "Save a blank template", Filter = "CSV file (*.csv)|*.csv", FileName = "AssetHawk template.csv", InitialDirectory = Desktop };
        if (dlg.ShowDialog() != true) return;
        try
        {
            CsvAssets.ExportFile(dlg.FileName, []);
            Toaster.Show($"Saved {Path.GetFileName(dlg.FileName)}. Fill it in, then import it.");
        }
        catch (Exception ex)
        {
            Prompts.Info("Couldn't save the template", ex.Message, Ic.Warning);
        }
    }

    public static void ImportWithPicker()
    {
        var dlg = new OpenFileDialog { Title = "Import assets", Filter = "CSV files (*.csv;*.txt)|*.csv;*.txt|All files (*.*)|*.*", InitialDirectory = Desktop };
        if (dlg.ShowDialog() != true) return;
        ImportFile(dlg.FileName);
    }

    public static void ImportFile(string path)
    {
        if (!ServerUi.CanChange()) return;
        CsvAssets.ImportResult result;
        try
        {
            result = CsvAssets.Import(File.ReadAllText(path));
        }
        catch (Exception ex)
        {
            Prompts.Info("Couldn't read that file", ex.Message, Ic.Warning);
            return;
        }
        var (fresh, dupes) = Split(result.Assets);
        if (fresh.Count == 0)
        {
            Prompts.Info("Nothing to import",
                result.Assets.Count == 0
                    ? "That file has no rows AssetHawk can read. The first row should be column names like First name, Email, Type, Model and Serial."
                    : $"All {dupes} rows have serial numbers that are already in AssetHawk.",
                Ic.Info);
            return;
        }
        string message = $"Add {fresh.Count} {(fresh.Count == 1 ? "asset" : "assets")} from {Path.GetFileName(path)}?";
        if (dupes > 0) message += $"\n\n{dupes} {(dupes == 1 ? "row is" : "rows are")} skipped because the serial number is already in AssetHawk.";
        if (result.UnknownColumns.Count > 0) message += $"\n\nThese columns aren't used: {string.Join(", ", result.UnknownColumns)}.";
        if (!Prompts.Confirm("Import assets?", message, "Import", danger: false)) return;
        if (fresh.Any(a => a.RecoveryKey.Length > 0) && KeyProtector.IsLocked && !KeyVaultUi.EnsureUnlocked())
        {
            Prompts.Info("Recovery keys are locked", "This file has recovery keys. Unlock them with the master password, then import again.", Ic.Lock);
            return;
        }
        AssetStore.AddRange(fresh);
        Toaster.Show($"Imported {fresh.Count} {(fresh.Count == 1 ? "asset" : "assets")}.");
        MainWindow.Instance?.GoTo("assets", force: true);
    }

    /// <summary>Drops rows whose serial is already saved (or repeats earlier in the same file).</summary>
    public static (List<Asset> Fresh, int Duplicates) Split(List<Asset> rows)
    {
        var seen = new HashSet<string>(AssetStore.Assets.Where(a => a.Serial.Length > 0).Select(a => a.Serial), StringComparer.OrdinalIgnoreCase);
        var fresh = new List<Asset>();
        int dupes = 0;
        foreach (var a in rows)
        {
            if (a.Serial.Length > 0 && !seen.Add(a.Serial)) { dupes++; continue; }
            fresh.Add(a);
        }
        return (fresh, dupes);
    }
}
