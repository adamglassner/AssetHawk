using System.IO;
using System.Text;
using AssetHawk.Models;

namespace AssetHawk.Services;

/// <summary>CSV import and export (opens in Excel, Google Sheets, GridHawk…).</summary>
public static class CsvAssets
{
    /// <summary>The columns AssetHawk writes, in order (the recovery key column only when asked for).</summary>
    public static readonly string[] Columns =
        ["First name", "Last name", "Email", "Type", "Status", "Manufacturer", "Model", "Serial", "RAM", "CPU", "Graphics", "SSD", "Asset tag", "Encryption", "Recovery key ID"];

    public const string KeyColumn = "Recovery key";

    public static string Export(IEnumerable<Asset> assets, bool includeKeys = false)
    {
        var sb = new StringBuilder();
        var cols = includeKeys ? Columns.Append(KeyColumn) : Columns;
        sb.AppendLine(string.Join(",", cols.Select(Quote)));
        foreach (var a in assets)
        {
            var row = new List<string> { a.FirstName, a.LastName, a.Email, a.Type, a.Status, a.Manufacturer, a.Model, a.Serial, a.Ram, a.Cpu, a.Graphics, a.Ssd, a.AssetTag, a.Encryption, a.RecoveryKeyId };
            if (includeKeys) row.Add(a.RecoveryKey);
            sb.AppendLine(string.Join(",", row.Select(Quote)));
        }
        return sb.ToString();
    }

    public static void ExportFile(string path, IEnumerable<Asset> assets, bool includeKeys = false) =>
        File.WriteAllText(path, Export(assets, includeKeys), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)); // BOM so Excel reads accents

    private static string Quote(string value)
    {
        value ??= "";
        // Stop spreadsheet apps from treating a value as a formula.
        if (value.Length > 0 && "=+-@".Contains(value[0]) && !double.TryParse(value, out _)) value = "'" + value;
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    /// <summary>Result of reading a CSV: the assets, and the rows that were skipped (blank).</summary>
    public sealed record ImportResult(List<Asset> Assets, int Skipped, List<string> UnknownColumns);

    /// <summary>
    /// Reads a CSV with a header row. Column names are matched loosely ("First Name", "first_name", "Serial number",
    /// "S/N", "Memory", "Processor", "GPU", "Storage", "Tag"…). A single "Name" column is split into first and last.
    /// </summary>
    public static ImportResult Import(string text)
    {
        var rows = Parse(text);
        var result = new List<Asset>();
        var unknown = new List<string>();
        if (rows.Count == 0) return new(result, 0, unknown);

        var header = rows[0];
        var map = new Dictionary<int, string>();
        for (int i = 0; i < header.Count; i++)
        {
            string? field = FieldFor(header[i]);
            if (field != null && !map.ContainsValue(field)) map[i] = field;
            else if (field == null && header[i].Trim().Length > 0) unknown.Add(header[i].Trim());
        }

        int skipped = 0;
        foreach (var row in rows.Skip(1))
        {
            if (row.All(string.IsNullOrWhiteSpace)) { skipped++; continue; }
            var a = new Asset { Type = "" };
            foreach (var (col, field) in map)
            {
                if (col >= row.Count) continue;
                string v = row[col].Trim();
                if (v.StartsWith('\'') && v.Length > 1 && "=+-@".Contains(v[1])) v = v[1..];
                switch (field)
                {
                    case "first": a.FirstName = v; break;
                    case "last": a.LastName = v; break;
                    case "name":
                        int sp = v.IndexOf(' ');
                        if (sp > 0) { a.FirstName = v[..sp]; a.LastName = v[(sp + 1)..].Trim(); }
                        else a.FirstName = v;
                        break;
                    case "email": a.Email = v; break;
                    case "type": a.Type = v; break;
                    case "manufacturer": a.Manufacturer = v; break;
                    case "model": a.Model = v; break;
                    case "serial": a.Serial = v; break;
                    case "ram": a.Ram = v; break;
                    case "cpu": a.Cpu = v; break;
                    case "graphics": a.Graphics = v; break;
                    case "ssd": a.Ssd = v; break;
                    case "tag": a.AssetTag = v; break;
                    case "status": a.Status = v; break;
                    case "encryption": a.Encryption = Encryptions.Canonical(v); break;
                    case "keyid": a.RecoveryKeyId = v; break;
                    case "key": a.RecoveryKey = v; break;
                }
            }
            // A key without an encryption type: BitLocker keys are all digits, otherwise FileVault for Macs.
            if (a.RecoveryKey.Length > 0 && a.Encryption.Length == 0)
                a.Encryption = a.RecoveryKey.Any(char.IsLetter) ? (a.Manufacturer.Contains("Apple", StringComparison.OrdinalIgnoreCase) ? Encryptions.FileVault : Encryptions.Other) : Encryptions.BitLocker;
            if (a.RecoveryKey.Length > 0 && Encryptions.Tidy(a.Encryption, a.RecoveryKey) is (var tidy, null)) a.RecoveryKey = tidy;
            // A row with laptop details but no type is a laptop.
            if (a.Type.Length == 0)
                a.Type = (a.Ram + a.Cpu + a.Graphics + a.Ssd + a.AssetTag + a.RecoveryKey).Length > 0 ? AssetTypes.Laptop : AssetTypes.Other;
            a.Normalize();
            result.Add(a);
        }
        return new(result, skipped, unknown);
    }

    private static string? FieldFor(string header)
    {
        string h = new string(header.Trim().ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        return h switch
        {
            "firstname" or "first" or "givenname" or "fname" => "first",
            "lastname" or "last" or "surname" or "familyname" or "lname" => "last",
            "name" or "fullname" or "assignedto" or "user" or "owner" or "employee" => "name",
            "email" or "emailaddress" or "mail" or "useremail" => "email",
            "type" or "assettype" or "devicetype" or "category" or "kind" => "type",
            "manufacturer" or "make" or "brand" or "vendor" => "manufacturer",
            "model" or "modelname" or "modelnumber" or "device" => "model",
            "serial" or "serialnumber" or "serialno" or "sn" or "servicetag" => "serial",
            "ram" or "memory" or "ramgb" => "ram",
            "cpu" or "processor" or "chip" => "cpu",
            "graphics" or "gpu" or "videocard" or "graphicscard" => "graphics",
            "ssd" or "storage" or "disk" or "drive" or "harddrive" or "ssdsize" => "ssd",
            "assettag" or "tag" or "assetnumber" or "assetno" or "assetid" => "tag",
            "status" or "state" or "condition" or "lifecycle" or "assetstatus" => "status",
            "encryption" or "diskencryption" or "encryptiontype" => "encryption",
            "recoverykeyid" or "keyid" or "bitlockerkeyid" or "keyprotectorid" or "recoverypasswordid" => "keyid",
            "recoverykey" or "bitlockerkey" or "bitlockerrecoverykey" or "filevaultkey" or "filevaultrecoverykey" or "recoverypassword" or "personalrecoverykey" => "key",
            _ => null,
        };
    }

    /// <summary>RFC 4180 CSV: quoted fields, doubled quotes, line breaks inside quotes. Also reads ; and tab separated files.</summary>
    public static List<List<string>> Parse(string text)
    {
        text = text.TrimStart('﻿');
        char sep = DetectSeparator(text);
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else quoted = false;
                }
                else field.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == sep) { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear();
                rows.Add(row); row = [];
            }
            else field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }

    private static char DetectSeparator(string text)
    {
        int end = text.IndexOfAny(['\r', '\n']);
        string first = end < 0 ? text : text[..end];
        int commas = first.Count(c => c == ','), semis = first.Count(c => c == ';'), tabs = first.Count(c => c == '\t');
        if (tabs > commas && tabs >= semis) return '\t';
        if (semis > commas) return ';';
        return ',';
    }
}
