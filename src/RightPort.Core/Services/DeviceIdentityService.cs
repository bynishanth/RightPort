using System.Security.Cryptography;
using System.Text;

namespace RightPort.Core.Services;

/// <summary>
/// Builds privacy-safe, salted SHA-256 device identity keys so raw serial numbers are never stored.
/// Strictly refuses to merge identical devices that lack a unique serial number.
/// </summary>
public sealed class DeviceIdentityService
{
    private readonly byte[] _salt;

    public DeviceIdentityService(byte[] salt)
    {
        if (salt.Length < 16)
            throw new ArgumentException("Local identity salt must be at least 16 bytes.", nameof(salt));
        _salt = salt;
    }

    public static byte[] CreateRandomSalt() => RandomNumberGenerator.GetBytes(32);

    public (string IdentityKey, bool HasUniqueSerial, bool IsAmbiguous) BuildIdentity(
        ushort vendorId,
        ushort productId,
        string? rawSerialNumber,
        string? pnpInstanceId,
        string? logicalPortKey)
    {
        var serial = NormalizeSerial(rawSerialNumber);
        bool hasUniqueSerial = LooksLikeUniqueSerial(serial);

        if (hasUniqueSerial)
        {
            string payload = $"SERIAL|{vendorId:X4}:{productId:X4}|{serial}";
            return ($"rp_s_{Hash(payload)}", true, false);
        }

        // Without a unique serial number, Windows generates instance IDs like `5&65afcb6&0&2`
        // that depend on the port. Scope the identity to instance/port so two identical
        // drives are NEVER falsely merged into one history record.
        string disambiguator = !string.IsNullOrWhiteSpace(pnpInstanceId)
            ? pnpInstanceId!.Trim().ToUpperInvariant()
            : (!string.IsNullOrWhiteSpace(logicalPortKey) ? logicalPortKey!.Trim().ToUpperInvariant() : Guid.NewGuid().ToString("N"));

        string ambiguousPayload = $"NOSERIAL|{vendorId:X4}:{productId:X4}|{disambiguator}";
        return ($"rp_a_{Hash(ambiguousPayload)}", false, true);
    }

    private string Hash(string input)
    {
        byte[] data = Encoding.UTF8.GetBytes(input);
        using var hmac = new HMACSHA256(_salt);
        byte[] digest = hmac.ComputeHash(data);
        return Convert.ToHexString(digest).ToLowerInvariant()[..24];
    }

    private static string NormalizeSerial(string? serial)
    {
        if (string.IsNullOrWhiteSpace(serial)) return string.Empty;
        return serial.Trim().ToUpperInvariant();
    }

    private static bool LooksLikeUniqueSerial(string serial)
    {
        if (string.IsNullOrWhiteSpace(serial) || serial.Length < 4) return false;
        // Windows PnP instance suffixes contain '&' when synthesized without a real serial.
        if (serial.Contains('&')) return false;

        // Filter out well-known generic placeholder serials baked into cheap USB bridges/cameras.
        string[] placeholders =
        [
            "0000", "00000", "000000", "00000000", "000000000000", "123456789", "1234567890",
            "0123456789", "12345678", "DEFAULT", "UNKNOWN", "NONE", "SERIAL", "200901010001"
        ];
        if (placeholders.Contains(serial, StringComparer.OrdinalIgnoreCase)) return false;
        if (serial.Distinct().Count() <= 1) return false; // e.g. "00000000" or "FFFFFFFF"
        return true;
    }
}
