using System.Text.Json;
using System.Text.Json.Serialization;
using ContactHawk.Models;

namespace ContactHawk.Sync;

/// <summary>
/// The ContactHawk Server sync API (version 1), shared by the app and the server. JSON, camelCase.
/// <list type="bullet">
/// <item><c>GET /api/v1/info</c> → <see cref="ServerInfo"/></item>
/// <item><c>POST /api/v1/login</c> <see cref="LoginRequest"/> → <see cref="LoginResponse"/></item>
/// <item><c>POST /api/v1/logout</c> (signs this device out)</item>
/// <item><c>POST /api/v1/sync</c> <see cref="SyncRequest"/> → <see cref="SyncResponse"/></item>
/// <item><c>GET /api/v1/devices</c> → <see cref="DeviceInfo"/>[]; <c>DELETE /api/v1/devices/{id}</c></item>
/// <item><c>POST /api/v1/password</c> <see cref="PasswordChange"/></item>
/// </list>
/// Everything but info and login needs <c>Authorization: Bearer &lt;token&gt;</c>. Errors come back as
/// <see cref="ErrorResponse"/> with an HTTP error status.
/// </summary>
public static class Protocol
{
    public const int Version = 1;
    public const int DefaultPort = 8592;
    public const string KindContact = "contact";
    public const string KindGroup = "group";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The fields of a contact that travel to the server (local-only bookkeeping is left out).</summary>
    public static string ContactData(Contact c)
    {
        var copy = c.Clone();
        copy.Dirty = false;
        copy.ServerRev = 0;
        copy.BookId = null;
        copy.SyncedBook = null;
        copy.AddressBook = AddressBooks.Server;
        return JsonSerializer.Serialize(copy, Json);
    }

    public static Contact? ReadContact(string? data) => data == null ? null : JsonSerializer.Deserialize<Contact>(data, Json);

    public static string GroupData(ContactGroup g)
    {
        var copy = new ContactGroup { Id = g.Id, Name = g.Name, Glyph = g.Glyph, Color = g.Color, RuleField = g.RuleField, RuleValue = g.RuleValue, Modified = g.Modified };
        return JsonSerializer.Serialize(copy, Json);
    }

    public static ContactGroup? ReadGroup(string? data) => data == null ? null : JsonSerializer.Deserialize<ContactGroup>(data, Json);
}

public sealed record ServerInfo(string App, string Version, int Protocol, bool NeedsSetup, bool Running);

public sealed record LoginRequest(string Username, string Password, string DeviceName, string Platform, string AppVersion);

public sealed record LoginResponse(string Token, string DeviceId, string Username, bool IsAdmin);

public sealed record PasswordChange(string OldPassword, string NewPassword);

/// <summary>An address book on the server: the person's own ("personal") or a shared one.</summary>
public sealed record BookInfo(string Id, string Name, bool Personal, bool CanEdit, int Members);

/// <summary>One contact or group, as sent and received. <c>Data</c> is the JSON from Protocol.ContactData/GroupData,
/// null when <c>Deleted</c>. <c>Rev</c> is the server's sequence number; <c>BaseRev</c> is the revision the
/// sender last saw (0 for new).</summary>
public sealed record SyncRecord(string Book, string Kind, string Id, long Rev, long BaseRev, bool Deleted, DateTime Modified, string? Data);

public sealed record SyncRequest(long Cursor, List<SyncRecord> Changes);

/// <summary>What changed since the request's cursor (including the sender's own accepted changes, with their new
/// revisions), the new cursor, the books this person can use, and the ids of changes the server turned down because a
/// newer edit was already there (those come back in <c>Records</c>).</summary>
public sealed record SyncResponse(long Cursor, List<SyncRecord> Records, List<BookInfo> Books, List<string> Conflicts);

public sealed record DeviceInfo(string Id, string Name, string Platform, string AppVersion, DateTime LastSeen, bool ThisDevice);

public sealed record ErrorResponse(string Error, string Message);
