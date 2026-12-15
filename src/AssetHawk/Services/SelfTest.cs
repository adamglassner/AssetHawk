using System.IO;
using System.Windows;
using System.Windows.Threading;
using AssetHawk.Models;
using AssetHawk.Views;

namespace AssetHawk.Services;

/// <summary>
/// <c>AssetHawk.exe --self-test &lt;file&gt;</c>: checks the asset rules (laptop fields, types, validation), CSV export
/// and import, the add/edit/delete flow on sample assets (never saved), the editor dialog, and opens every page with
/// filters and search in light and dark mode. Writes PASS/FAIL lines to the file and exits with the number of failures.
/// Used by CI.
/// </summary>
public static class SelfTest
{
    public static string? OutputFile { get; set; }
    public static bool IsRunning => OutputFile != null;

    private static int _failures;

    public static void RecordUnhandled(Exception ex) => Fail("unhandled", new Exception(ex.ToString().Replace(Environment.NewLine, " | ")));

    private static void Write(string line)
    {
        try { File.AppendAllText(OutputFile!, line + Environment.NewLine); } catch { /* best effort */ }
    }

    private static void Pass(string what) => Write($"PASS  {what}");

    private static void Fail(string what, Exception ex)
    {
        _failures++;
        Write($"FAIL  {what}: {ex.GetType().Name}: {ex.Message}");
    }

    private static System.Threading.Timer? _watchdog;
    private static volatile string _current = "starting up";

    /// <summary>Called at startup: clears the output file and, if the run hangs, writes what it was doing and exits.</summary>
    public static void StartWatchdog()
    {
        try { File.WriteAllText(OutputFile!, ""); } catch { /* best effort */ }
        _watchdog = new System.Threading.Timer(_ =>
        {
            try { File.AppendAllText(OutputFile!, $"FAIL  watchdog: still running after 3 minutes (last step: {_current})" + Environment.NewLine); } catch { }
            Environment.Exit(99);
        }, null, TimeSpan.FromMinutes(3), Timeout.InfiniteTimeSpan);
    }

    private static async Task Check(string what, Func<Task> action)
    {
        _current = what;
        try { await action(); Pass(what); }
        catch (Exception ex) { Fail(what, ex); }
    }

    private static Task Check(string what, Action action) => Check(what, () => { action(); return Task.CompletedTask; });

    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static Task Idle() => Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    public static async Task<int> RunAsync(MainWindow window)
    {
        Write($"AssetHawk {App.VersionText} self-test, {DateTime.Now:yyyy-MM-dd h:mm tt}");

        await Check("sample assets load", () =>
        {
            var all = AssetStore.Assets;
            Expect(all.Count >= 10, $"{all.Count} assets");
            Expect(all.Select(a => a.Id).Distinct().Count() == all.Count, "duplicate ids");
            Expect(all.Any(a => a.IsLaptop) && all.Any(a => !a.IsLaptop), "needs laptops and other types");
            Expect(all.Any(a => !a.IsAssigned), "needs an unassigned asset");
        });

        await Check("laptop fields are only kept for laptops", () =>
        {
            var a = new Asset { Type = "Phone", Manufacturer = "Apple", Model = "iPhone", Ram = "8 GB", Cpu = "A17", Graphics = "x", Ssd = "256 GB", AssetTag = "T-1" };
            a.Normalize();
            Expect(a.Ram == "" && a.Cpu == "" && a.Graphics == "" && a.Ssd == "" && a.AssetTag == "", "phone kept laptop fields");
            var l = new Asset { Type = "notebook", FirstName = " Maya ", Ram = " 16 GB ", AssetTag = " AH-9 " };
            l.Normalize();
            Expect(l.IsLaptop && l.Type == AssetTypes.Laptop, "notebook should be a laptop");
            Expect(l.Ram == "16 GB" && l.AssetTag == "AH-9" && l.FirstName == "Maya", "laptop fields trimmed");
        });

        await Check("asset types", () =>
        {
            Expect(AssetTypes.Canonical("laptop") == AssetTypes.Laptop, "laptop");
            Expect(AssetTypes.Canonical("PC") == AssetTypes.Desktop, "pc");
            Expect(AssetTypes.Canonical("iPhone") == AssetTypes.Phone, "iphone");
            Expect(AssetTypes.Canonical("") == AssetTypes.Other, "blank");
            Expect(AssetTypes.Canonical("Projector") == "Projector", "custom types are kept");
            foreach (var t in AssetTypes.All) Expect(!string.IsNullOrEmpty(AssetTypes.Glyph(t)), "glyph for " + t);
        });

        await Check("names, titles and search", () =>
        {
            var a = new Asset { FirstName = "Maya", LastName = "Chen", Email = "maya@example.com", Type = AssetTypes.Laptop, Manufacturer = "Dell", Model = "Latitude 7440", Serial = "ABC123", Cpu = "Core i7" };
            Expect(a.FullName == "Maya Chen" && a.AssignedTo == "Maya Chen", "name");
            Expect(a.Title == "Dell Latitude 7440", "title");
            Expect(a.Matches("chen abc") && a.Matches("i7") && !a.Matches("lenovo"), "search");
            Expect(new Asset { Type = "Monitor" }.AssignedTo == "Unassigned", "unassigned");
        });

        await Check("validation", () =>
        {
            var existing = AssetStore.Assets.First(x => x.IsLaptop && x.Serial.Length > 0 && x.AssetTag.Length > 0);
            Expect(AssetEditor.Validate(new Asset { Email = "not-an-email", Model = "X" }) != null, "bad email accepted");
            Expect(AssetEditor.Validate(new Asset { Type = AssetTypes.Monitor }) != null, "empty asset accepted");
            Expect(AssetEditor.Validate(new Asset { LastName = "Chen", Model = "X" }) != null, "last name without first accepted");
            Expect(AssetEditor.Validate(new Asset { Model = "X", Serial = existing.Serial.ToLowerInvariant() }) != null, "duplicate serial accepted");
            Expect(AssetEditor.Validate(new Asset { Type = AssetTypes.Laptop, Model = "X", AssetTag = existing.AssetTag }) != null, "duplicate asset tag accepted");
            Expect(AssetEditor.Validate(existing) == null, "an existing asset should validate against itself");
            Expect(AssetEditor.Validate(new Asset { FirstName = "Ana", Email = "ana@example.com", Type = AssetTypes.Phone, Model = "Pixel 8", Serial = "NEW-1" }) == null, "a good asset was refused");
        });

        await Check("CSV export and import round trip", () =>
        {
            var tricky = new Asset { FirstName = "Zoë", LastName = "O'Neil, Jr.", Email = "zoe@example.com", Type = AssetTypes.Laptop, Manufacturer = "Lenovo", Model = "ThinkPad \"X1\" Carbon", Serial = "PF-1", Ram = "32 GB", Cpu = "Intel Core Ultra 7", Graphics = "Intel Arc", Ssd = "1 TB", AssetTag = "=HYPERLINK(1)" };
            tricky.Normalize();
            var list = AssetStore.Assets.Append(tricky).ToList();
            string csv = CsvAssets.Export(list, includeKeys: true);
            Expect(csv.Contains("'=HYPERLINK(1)"), "formula not guarded");
            Expect(!CsvAssets.Export(list).Contains(list.First(a => a.RecoveryKey.Length > 0).RecoveryKey), "recovery keys exported without asking");
            var back = CsvAssets.Import(csv).Assets;
            Expect(back.Count == list.Count, $"{back.Count} rows back, expected {list.Count}");
            for (int i = 0; i < list.Count; i++)
            {
                var a = list[i]; var b = back[i];
                Expect(a.FirstName == b.FirstName && a.LastName == b.LastName && a.Email == b.Email && a.Type == b.Type && a.Manufacturer == b.Manufacturer
                       && a.Model == b.Model && a.Serial == b.Serial && a.Ram == b.Ram && a.Cpu == b.Cpu && a.Graphics == b.Graphics && a.Ssd == b.Ssd
                       && a.AssetTag == b.AssetTag && a.Status == b.Status && a.Encryption == b.Encryption && a.RecoveryKeyId == b.RecoveryKeyId
                       && a.RecoveryKey == b.RecoveryKey, $"row {i + 1} ({a.Title}) changed");
            }
        });

        await Check("CSV import with other column names", () =>
        {
            string csv = "Name;E-mail;Device Type;Make;Model;Serial Number;Memory;Processor;GPU;Storage;Tag;Notes\r\n" +
                         "Maya Chen;maya@example.com;Notebook;Dell;Latitude;S1;16 GB;i7;Iris;512 GB;AH-1;hello\r\n" +
                         ";;;;;;;;;;;\r\n" +
                         "\"Lee, Sam\";;Monitor;Dell;\"U27\nQE\";S2;;;;;;\r\n";
            var r = CsvAssets.Import(csv);
            Expect(r.Assets.Count == 2 && r.Skipped == 1, $"{r.Assets.Count} rows, {r.Skipped} skipped");
            var a = r.Assets[0];
            Expect(a.FirstName == "Maya" && a.LastName == "Chen" && a.Email == "maya@example.com", "name/email");
            Expect(a.IsLaptop && a.Ram == "16 GB" && a.Cpu == "i7" && a.Graphics == "Iris" && a.Ssd == "512 GB" && a.AssetTag == "AH-1", "laptop fields");
            Expect(r.Assets[1].Type == AssetTypes.Monitor && r.Assets[1].Model == "U27\nQE", "quoted field with a line break");
            Expect(r.UnknownColumns.Contains("Notes"), "unknown column not reported");
        });

        await Check("statuses", () =>
        {
            Expect(AssetStatuses.Canonical("in USE") == AssetStatuses.InUse, "in use");
            Expect(AssetStatuses.Canonical("spare") == AssetStatuses.InStock, "spare");
            Expect(AssetStatuses.Canonical("RMA") == AssetStatuses.InRepair, "rma");
            Expect(AssetStatuses.Canonical("decommissioned") == AssetStatuses.Retired, "decommissioned");
            Expect(AssetStatuses.Canonical("stolen") == AssetStatuses.Lost, "stolen");
            Expect(AssetStatuses.Canonical("loaner") == "Loaner", "custom statuses match regardless of case");
            Expect(AssetStatuses.Canonical("Awaiting pickup") == "Awaiting pickup", "unknown statuses are kept");
            var a = new Asset { FirstName = "A", Model = "X" }; a.Normalize();
            Expect(a.Status == AssetStatuses.InUse, "an assigned asset without a status should be in use");
            var b = new Asset { Model = "X" }; b.Normalize();
            Expect(b.Status == AssetStatuses.InStock, "an unassigned asset without a status should be in stock");
            foreach (var st in AssetStatuses.All) Expect(AssetStatuses.Colors(st).Fg.StartsWith("Brush."), "colors for " + st);
        });

        await Check("custom statuses: add, rename, remove", () =>
        {
            Expect(AssetStore.AddStatus("In use") != null, "a built-in name was accepted");
            Expect(AssetStore.AddStatus("  ") != null, "a blank name was accepted");
            Expect(AssetStore.AddStatus("To be wiped") == null && AssetStatuses.All.Contains("To be wiped"), "not added");
            var a = new Asset { Model = "Test", Serial = "SELFTEST-ST", Status = "to be WIPED" };
            AssetStore.Save(a);
            Expect(AssetStore.Find(a.Id)!.Status == "To be wiped", "status not matched to the custom one");
            Expect(AssetStore.RenameStatus("To be wiped", "Wipe pending") == null && AssetStore.Find(a.Id)!.Status == "Wipe pending", "rename didn't follow through");
            Expect(AssetStore.RenameStatus(AssetStatuses.Retired, "Gone") != null, "a built-in status was renamed");
            AssetStore.RemoveStatus("Wipe pending", AssetStatuses.InStock);
            Expect(!AssetStatuses.All.Contains("Wipe pending") && AssetStore.Find(a.Id)!.Status == AssetStatuses.InStock, "remove didn't move assets");
            var b = new Asset { Model = "Test 2", Serial = "SELFTEST-ST2", Status = "Awaiting pickup" };
            AssetStore.Save(b);
            Expect(AssetStatuses.Custom.Contains("Awaiting pickup"), "a new status on an asset wasn't remembered");
            AssetStore.RemoveStatus("Awaiting pickup", AssetStatuses.InStock);
            AssetStore.Delete(a);
            AssetStore.Delete(b);
        });

        await Check("recovery keys: format checks", () =>
        {
            var (bl, err) = Encryptions.Tidy(Encryptions.BitLocker, "512836 104566 633028 271909 490017 112475 638044 219802");
            Expect(err == null && bl == "512836-104566-633028-271909-490017-112475-638044-219802", "BitLocker key not tidied: " + bl);
            Expect(Encryptions.Tidy(Encryptions.BitLocker, "512836-104566-633028").Error != null, "short BitLocker key accepted");
            Expect(Encryptions.Tidy(Encryptions.BitLocker, "ABCD-EFGH").Error != null, "letters in a BitLocker key accepted");
            var (fv, fverr) = Encryptions.Tidy(Encryptions.FileVault, "hkq72mxpr9td4wlc8nbzf3jv");
            Expect(fverr == null && fv == "HKQ7-2MXP-R9TD-4WLC-8NBZ-F3JV", "FileVault key not tidied: " + fv);
            Expect(Encryptions.Tidy(Encryptions.FileVault, "institutional-key-123").Key == "institutional-key-123", "other FileVault keys should be kept");
            Expect(Encryptions.Canonical("FileVault 2") == Encryptions.FileVault && Encryptions.Canonical("none") == "", "encryption names");
            Expect(AssetEditor.Validate(new Asset { Type = AssetTypes.Laptop, Model = "X", RecoveryKey = "123" }) != null, "a key without an encryption type was accepted");
            Expect(AssetEditor.Validate(new Asset { Type = AssetTypes.Laptop, Model = "X", Encryption = Encryptions.BitLocker, RecoveryKey = "123" }) != null, "a bad BitLocker key was accepted");
        });

        await Check("recovery keys are saved encrypted and only for laptops and desktops", () =>
        {
            string key = "512836-104566-633028-271909-490017-112475-638044-219802";
            var a = new Asset { Type = AssetTypes.Laptop, Model = "X", Encryption = Encryptions.BitLocker, RecoveryKey = key, RecoveryKeyId = "7F3A2C91" };
            string json = System.Text.Json.JsonSerializer.Serialize(a);
            Expect(!json.Contains(key) && !json.Contains("512836"), "the key is in the saved JSON in plain text");
            Expect(json.Contains("dpapi:"), "the key wasn't saved");
            var back = System.Text.Json.JsonSerializer.Deserialize<Asset>(json)!;
            Expect(back.RecoveryKey == key && !back.RecoveryKeyUnreadable, "the key didn't come back");
            Expect(back.Clone().RecoveryKey == key, "copying an asset lost the key");

            // As if saved by another Windows account (JSON escapes + in base64, so set it directly)
            var foreign = new Asset { Type = AssetTypes.Laptop, Model = "X", Encryption = Encryptions.BitLocker, RecoveryKeyProtected = "dpapi:AAAA" };
            Expect(foreign.RecoveryKeyUnreadable && foreign.HasRecoveryKey && foreign.RecoveryKey == "", "a key from another account should be unreadable");
            foreign.Normalize();
            Expect(System.Text.Json.JsonSerializer.Serialize(foreign).Contains("dpapi:AAAA"), "an unreadable key was dropped on save");

            var desktop = new Asset { Type = AssetTypes.Desktop, Model = "X", Encryption = Encryptions.BitLocker, RecoveryKey = key };
            desktop.Normalize();
            Expect(desktop.RecoveryKey == key, "desktops should keep keys");
            var phone = new Asset { Type = AssetTypes.Phone, Model = "X", Encryption = Encryptions.BitLocker, RecoveryKey = key, RecoveryKeyId = "1" };
            phone.Normalize();
            Expect(phone.RecoveryKey == "" && phone.Encryption == "" && phone.RecoveryKeyId == "", "a phone kept a recovery key");
            Expect(AssetStore.Assets.Any(x => x.RecoveryKey.Length > 0), "sample keys missing");
        });

        await Check("master password: set, lock, unlock, change, remove", () =>
        {
            string key = "512836-104566-633028-271909-490017-112475-638044-219802";
            var a = AssetStore.Assets.First(x => x.RecoveryKey == key);
            Expect(SetMasterPasswordDialog.Check("short", "short") != null, "short password accepted");
            Expect(SetMasterPasswordDialog.Check("long enough pw", "long enough pX") != null, "mismatch accepted");
            Expect(SetMasterPasswordDialog.Check("long enough pw", "long enough pw") == null, "good password refused");

            AssetStore.SetMasterPassword("correct horse battery", remember: false);
            Expect(KeyProtector.HasMasterPassword && !KeyProtector.IsLocked, "not set up");
            Expect(KeyProtector.IsMasterBlob(a.RecoveryKeyProtected), "key not moved to the master password");
            string json = System.Text.Json.JsonSerializer.Serialize(a);
            Expect(!json.Contains("512836"), "plain key in JSON");

            AssetStore.Lock();
            Expect(KeyProtector.IsLocked && a.RecoveryKeyLocked && a.RecoveryKey == "" && a.HasRecoveryKey, "lock didn't hide the key");
            var copy = System.Text.Json.JsonSerializer.Deserialize<Asset>(json)!;
            Expect(copy.RecoveryKeyLocked, "a saved key should load locked");
            Expect(!AssetStore.Unlock("wrong password here", false) && KeyProtector.IsLocked, "wrong password unlocked");
            Expect(AssetStore.Unlock("correct horse battery", false) && a.RecoveryKey == key, "right password didn't unlock");
            Expect(copy.Reopen() == false && copy.RecoveryKey == key, "a loaded key didn't open after unlocking");

            AssetStore.ChangeMasterPassword("new master password 2", remember: false);
            AssetStore.Lock();
            Expect(!AssetStore.Unlock("correct horse battery", false), "old password still works");
            Expect(AssetStore.Unlock("new master password 2", false) && a.RecoveryKey == key, "new password doesn't work");

            AssetStore.RemoveMasterPassword();
            Expect(!KeyProtector.HasMasterPassword && KeyProtector.IsDpapiBlob(a.RecoveryKeyProtected) && a.RecoveryKey == key, "remove didn't go back to DPAPI");
        });

        await Check("import skips serials already saved", () =>
        {
            var existing = AssetStore.Assets.First(x => x.Serial.Length > 0);
            var rows = new List<Asset> { new() { Model = "A", Serial = existing.Serial }, new() { Model = "B", Serial = "FRESH-1" }, new() { Model = "C", Serial = "fresh-1" }, new() { Model = "D" } };
            var (fresh, dupes) = ImportExportView.Split(rows);
            Expect(fresh.Count == 2 && dupes == 2, $"{fresh.Count} fresh, {dupes} duplicates");
        });

        await Check("add, edit and delete (in memory)", () =>
        {
            int before = AssetStore.Assets.Count;
            var a = new Asset { FirstName = "Test", LastName = "Person", Type = AssetTypes.Tablet, Manufacturer = "Apple", Model = "iPad", Serial = "SELFTEST-1" };
            AssetStore.Save(a);
            Expect(AssetStore.Assets.Count == before + 1 && AssetStore.Find(a.Id) != null, "not added");
            var edit = a.Clone();
            edit.Type = AssetTypes.Laptop;
            edit.Ram = "8 GB";
            AssetStore.Save(edit);
            Expect(AssetStore.Assets.Count == before + 1 && AssetStore.Find(a.Id)!.Ram == "8 GB", "not updated");
            AssetStore.Delete(edit);
            Expect(AssetStore.Assets.Count == before && AssetStore.Find(a.Id) == null, "not deleted");
        });

        await Check("asset editor dialog (new, laptop details appear only for laptops)", async () =>
        {
            var dlg = new AssetEditor();
            dlg.Show();
            await Idle();
            Expect(dlg.LaptopSectionVisible, "a new asset starts as a laptop");
            dlg.PickType(AssetTypes.Phone);
            await Idle();
            Expect(!dlg.LaptopSectionVisible, "laptop details shown for a phone");
            Expect(dlg.Check() != null, "an empty asset should not save");
            dlg.Close();

            var laptop = AssetStore.Assets.First(a => a.IsLaptop);
            var edit = new AssetEditor(laptop);
            edit.Show();
            await Idle();
            Expect(edit.LaptopSectionVisible, "laptop details hidden for a laptop");
            Expect(edit.Check() == null, "an unchanged laptop should save");
            edit.Close();

            var fresh = new AssetEditor();
            fresh.Show();
            await Idle();
            Expect(fresh.EncryptionSectionVisible, "encryption hidden for a laptop");
            fresh.PickType(AssetTypes.Desktop);
            await Idle();
            Expect(fresh.EncryptionSectionVisible && !fresh.LaptopSectionVisible, "a desktop should show encryption but not laptop details");
            fresh.PickType(AssetTypes.Monitor);
            await Idle();
            Expect(!fresh.EncryptionSectionVisible, "encryption shown for a monitor");
            fresh.PickType(AssetTypes.Laptop);
            fresh.PickEncryption(Encryptions.BitLocker);
            fresh.TypeKey("12345");
            fresh.TypeCustomStatus("Imaging");
            Expect(fresh.Check() is string e1 && e1.Contains("48"), "a short BitLocker key should be refused");
            fresh.TypeKey("512836104566633028271909490017112475638044219802");
            Expect(fresh.Check() is string e2 && e2.Contains("manufacturer"), "expected the empty-asset message next");
            fresh.Close();
        });

        foreach (var mode in new[] { AppTheme.Light, AppTheme.Dark })
        {
            await Check($"every page ({mode.ToLowerInvariant()})", async () =>
            {
                App.ApplyTheme(mode);
                foreach (var m in Modules.All)
                {
                    _current = $"page {m.Key} ({mode})";
                    window.GoTo(m.Key, force: true);
                    await Idle();
                    Expect(window.CurrentPage != null, "no page for " + m.Key);
                }
            });
        }

        await Check("assets page filters, sorting and search", async () =>
        {
            foreach (var sort in new[] { "type", "status", "person", "updated", "name" })
            {
                App.Settings.SortBy = sort;
                AssetsView.PresetFilter("all");
                window.GoTo("assets", force: true);
                await Idle();
            }
            foreach (var st in new[] { AssetStatuses.InUse, AssetStatuses.Retired, "Loaner", "Nope" })
            {
                AssetsView.PresetFilter("all", status: st);
                window.GoTo("assets", force: true);
                await Idle();
            }
            App.Settings.SortBy = "status";
            foreach (var t in new[] { AssetTypes.Laptop, AssetTypes.Phone, "unassigned", "Nope" })
            {
                AssetsView.PresetFilter(t);
                window.GoTo("assets", force: true);
                await Idle();
            }
            AssetsView.PresetFilter("all", "dell");
            window.GoTo("assets", force: true);
            await Idle();
            AssetsView.PresetFilter("all", "zzzz-no-match");
            window.GoTo("assets", force: true);
            await Idle();
            AssetsView.PresetFilter("all");
        });

        await Check("settings with a master password (locked and unlocked)", async () =>
        {
            AssetStore.SetMasterPassword("settings test pw 1", remember: false);
            window.GoTo("settings", force: true);
            await Idle();
            AssetStore.Lock();
            window.GoTo("settings", force: true);
            await Idle();
            window.GoTo("assets", force: true);
            await Idle();
            Expect(AssetStore.Unlock("settings test pw 1", false), "unlock");
            AssetStore.RemoveMasterPassword();
        });

        await Check("changes refresh the open page", async () =>
        {
            window.GoTo("people", force: true);
            await Idle();
            var a = new Asset { FirstName = "New", LastName = "Hire", Email = "new.hire@example.com", Type = AssetTypes.Laptop, Model = "Test", Serial = "SELFTEST-2" };
            AssetStore.Save(a);
            await Idle();
            AssetStore.Delete(a);
            await Idle();
        });

        await Check("empty list", async () =>
        {
            var keep = AssetStore.Assets.ToList();
            foreach (var a in keep) AssetStore.Delete(a);
            foreach (var m in Modules.All) { window.GoTo(m.Key, force: true); await Idle(); }
            AssetStore.AddRange(keep.Select(a => a.Clone()));
            Expect(AssetStore.Assets.Count == keep.Count, "couldn't restore the sample assets");
        });

        Write(_failures == 0 ? "All checks passed." : $"{_failures} check(s) failed.");
        return _failures;
    }
}
