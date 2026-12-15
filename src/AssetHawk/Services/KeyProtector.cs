using System.Security.Cryptography;
using System.Text;

namespace AssetHawk.Services;

/// <summary>
/// Encrypts BitLocker and FileVault recovery keys before they're saved, with Windows DPAPI for the signed-in Windows
/// account. Only that account, on that PC, can read them back; anyone who copies assets.json sees "dpapi:…" gibberish.
/// </summary>
public static class KeyProtector
{
    private const string Prefix = "dpapi:";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AssetHawk.RecoveryKey.v1");

    public static string Protect(string plain)
    {
        if (plain.Length == 0) return "";
        byte[] data = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser);
        return Prefix + Convert.ToBase64String(data);
    }

    /// <summary>(true, key) when it could be decrypted (or was empty); (false, "") when it belongs to another account or PC.</summary>
    public static (bool Ok, string Plain) TryUnprotect(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return (true, "");
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal)) return (false, "");
        try
        {
            byte[] data = ProtectedData.Unprotect(Convert.FromBase64String(stored[Prefix.Length..]), Entropy, DataProtectionScope.CurrentUser);
            return (true, Encoding.UTF8.GetString(data));
        }
        catch
        {
            return (false, "");
        }
    }
}
