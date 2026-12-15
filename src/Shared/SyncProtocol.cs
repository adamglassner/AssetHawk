using System.Text.Json;
using System.Text.Json.Serialization;

namespace AssetHawk.Sync;

/// <summary>
/// The AssetHawk Server sync API (version 1), shared by the app and the server. JSON, camelCase.
/// <list type="bullet">
/// <item><c>GET /api/v1/info</c> → <see cref="ServerInfo"/></item>
/// <item><c>POST /api/v1/login</c> <see cref="LoginRequest"/> → <see cref="LoginResponse"/></item>
/// <item><c>POST /api/v1/logout</c> (signs this device out)</item>
/// <item><c>POST /api/v1/sync</c> <see cref="SyncRequest"/> → <see cref="SyncResponse"/></item>
/// </list>
/// Everything but info and login needs <c>Authorization: Bearer &lt;token&gt;</c>. Errors come back as
/// <see cref="ErrorResponse"/> with an HTTP error status.
///
/// Everyone on a server shares one asset list. Records are an asset (kind "asset", data = the asset's JSON, with its
/// recovery key only ever as a master-password blob "mp:…"), the custom statuses (kind "settings", id "statuses") and
/// the master password check values (kind "vault", id "vault"). The server never sees a master password or a plain key.
/// </summary>
public static class Protocol
{
    public const int Version = 1;
    public const int DefaultPort = 8594;
    public const string KindAsset = "asset";
    public const string KindSettings = "settings";
    public const string KindVault = "vault";
    public const string StatusesId = "statuses";
    public const string VaultId = "vault";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

public sealed record ServerInfo(string App, string Version, int Protocol, bool NeedsSetup, bool Running);

public sealed record LoginRequest(string Username, string Password, string DeviceName, string Platform, string AppVersion);

/// <summary><c>CanEdit</c> is false for view-only accounts (their changes are turned down).</summary>
public sealed record LoginResponse(string Token, string DeviceId, string Username, bool IsAdmin, bool CanEdit);

/// <summary>One record, as sent and received. <c>Rev</c> is the server's sequence number; <c>BaseRev</c> is the revision
/// the sender last saw (0 for new). <c>Data</c> is null when <c>Deleted</c>.</summary>
public sealed record SyncRecord(string Kind, string Id, long Rev, long BaseRev, bool Deleted, DateTime Modified, string? Data);

public sealed record SyncRequest(long Cursor, List<SyncRecord> Changes);

/// <summary>Everything that changed since the request's cursor (including the sender's own accepted changes, with their
/// new revisions), the new cursor, and the ids of changes turned down because someone saved a newer version first (or
/// the account is view-only); the server's version of those is in <c>Records</c>.</summary>
public sealed record SyncResponse(long Cursor, List<SyncRecord> Records, List<string> Conflicts, bool CanEdit);

public sealed record ErrorResponse(string Error, string Message);
