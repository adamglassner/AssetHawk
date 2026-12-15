using System.Security.Cryptography;
using System.Text;

namespace AssetHawk.Services;

/// <summary>What assets.json keeps about the master password: never the password, only a salt and a check value.</summary>
public sealed class VaultInfo
{
    public string Salt { get; set; } = "";
    public int Iterations { get; set; }
    /// <summary>A known text sealed with the key, so a wrong password can be told apart from a right one.</summary>
    public string Check { get; set; } = "";
}

/// <summary>
/// Encrypts BitLocker and FileVault recovery keys before they're saved, in one of two ways:
/// <list type="bullet">
/// <item>No master password (default): Windows DPAPI for the signed-in Windows account ("dpapi:…"). Only that account on
/// that PC can read the keys.</item>
/// <item>Master password: AES-256 + HMAC-SHA256 with a key made from the password by PBKDF2-SHA256 ("mp:…"). Anyone with
/// the password can read the keys, on any PC, which is what a shared asset list needs.</item>
/// </list>
/// </summary>
public static class KeyProtector
{
    private const string DpapiPrefix = "dpapi:";
    private const string MasterPrefix = "mp:";
    private const string CheckText = "AssetHawk master password check";
    public const int Iterations = 600_000;
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AssetHawk.RecoveryKey.v1");

    private static VaultInfo? _vault;
    private static byte[]? _key;

    /// <summary>The master password setup of the open asset list, or null when keys use DPAPI.</summary>
    public static VaultInfo? Vault => _vault;
    public static bool HasMasterPassword => _vault != null;
    /// <summary>A master password is set but hasn't been entered yet.</summary>
    public static bool IsLocked => _vault != null && _key == null;

    /// <summary>The unlocked key (for "remember on this PC").</summary>
    internal static byte[]? CurrentKey => _key;

    /// <summary>Called when an asset list is opened: its master password setup (or none), locked.</summary>
    public static void SetVault(VaultInfo? vault)
    {
        _vault = vault;
        _key = null;
    }

    private static byte[] Derive(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, 64);

    /// <summary>Makes a new master password setup and unlocks it.</summary>
    public static VaultInfo CreateVault(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] key = Derive(password, salt, Iterations);
        _vault = new VaultInfo { Salt = Convert.ToBase64String(salt), Iterations = Iterations, Check = Seal(key, CheckText) };
        _key = key;
        return _vault;
    }

    /// <summary>True when the password is right (the keys are then readable).</summary>
    public static bool Unlock(string password)
    {
        if (_vault == null) return true;
        try
        {
            byte[] key = Derive(password, Convert.FromBase64String(_vault.Salt), _vault.Iterations > 0 ? _vault.Iterations : Iterations);
            return UnlockWithKey(key);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Unlocks with a remembered key (if it still matches the check value).</summary>
    public static bool UnlockWithKey(byte[]? key)
    {
        if (_vault == null || key == null || key.Length != 64) return false;
        if (Open(key, _vault.Check) != CheckText) return false;
        _key = key;
        return true;
    }

    public static void Lock() => _key = null;

    /// <summary>Back to DPAPI (no master password).</summary>
    public static void RemoveVault()
    {
        _vault = null;
        _key = null;
    }

    public static bool IsMasterBlob(string? stored) => stored != null && stored.StartsWith(MasterPrefix, StringComparison.Ordinal);
    public static bool IsDpapiBlob(string? stored) => stored != null && stored.StartsWith(DpapiPrefix, StringComparison.Ordinal);

    /// <summary>Encrypts a key the current way. Needs the master password to be unlocked when one is set.</summary>
    public static string Protect(string plain)
    {
        if (plain.Length == 0) return "";
        if (_vault != null)
        {
            if (_key == null) throw new InvalidOperationException("Recovery keys are locked. Unlock them with the master password first.");
            return MasterPrefix + Seal(_key, plain);
        }
        return DpapiPrefix + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser));
    }

    /// <summary>(true, key) when it could be decrypted (or was empty); (false, "") when it's locked or belongs to another account, PC or password.</summary>
    public static (bool Ok, string Plain) TryUnprotect(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return (true, "");
        try
        {
            if (stored.StartsWith(MasterPrefix, StringComparison.Ordinal))
                return _key != null && Open(_key, stored[MasterPrefix.Length..]) is string plain ? (true, plain) : (false, "");
            if (stored.StartsWith(DpapiPrefix, StringComparison.Ordinal))
                return (true, Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored[DpapiPrefix.Length..]), Entropy, DataProtectionScope.CurrentUser)));
        }
        catch
        {
            // fall through: unreadable
        }
        return (false, "");
    }

    // ----- AES-256-CBC + HMAC-SHA256 (encrypt-then-MAC): base64(iv | ciphertext | mac) -----

    private static string Seal(byte[] key, string plain)
    {
        byte[] iv = RandomNumberGenerator.GetBytes(16);
        using var aes = Aes.Create();
        aes.Key = key[..32];
        byte[] ct = aes.EncryptCbc(Encoding.UTF8.GetBytes(plain), iv, PaddingMode.PKCS7);
        byte[] body = [.. iv, .. ct];
        byte[] mac = HMACSHA256.HashData(key[32..], body);
        return Convert.ToBase64String([.. body, .. mac]);
    }

    private static string? Open(byte[] key, string sealedText)
    {
        try
        {
            byte[] data = Convert.FromBase64String(sealedText);
            if (data.Length < 16 + 16 + 32) return null;
            byte[] body = data[..^32], mac = data[^32..];
            if (!CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key[32..], body), mac)) return null;
            using var aes = Aes.Create();
            aes.Key = key[..32];
            return Encoding.UTF8.GetString(aes.DecryptCbc(body[16..], body[..16], PaddingMode.PKCS7));
        }
        catch
        {
            return null;
        }
    }

    // ----- "Remember on this PC": the unlocked key, DPAPI-protected for this Windows account -----

    public static string RememberKey(byte[] key) =>
        Convert.ToBase64String(ProtectedData.Protect(key, Entropy, DataProtectionScope.CurrentUser));

    public static byte[]? RecallKey(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return null;
        try { return ProtectedData.Unprotect(Convert.FromBase64String(stored), Entropy, DataProtectionScope.CurrentUser); }
        catch { return null; }
    }
}
