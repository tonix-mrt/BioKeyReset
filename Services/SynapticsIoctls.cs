using VeriMarkManager.Native;

namespace VeriMarkManager.Services;

/// <summary>
/// Aus dem installierten Treiber synaWudfBioUsb123.dll / synaFpAdapter123.dll (v6.0.25.1123)
/// verifizierte IOCTL-Codes (FILE_DEVICE_BIOMETRIC = 0x44, METHOD_BUFFERED, FILE_ANY_ACCESS).
/// </summary>
public static class SynapticsIoctls
{
    public const uint FILE_DEVICE_BIOMETRIC = 0x0044;
    public const uint METHOD_BUFFERED = 0;
    public const uint FILE_ANY_ACCESS = 0;

    public static uint CtlCode(uint deviceType, uint function, uint method, uint access)
        => (deviceType << 16) | (access << 14) | (function << 2) | method;

    // Standard-WBDI
    public const uint IOCTL_BIOMETRIC_GET_ATTRIBUTES = 0x00440004; // fn=0x001 -> OnGetAttributes
    public const uint IOCTL_BIOMETRIC_RESET = 0x00440008;          // fn=0x002 -> OnReset (Out: 8 B)

    // Synaptics kensington-123 Vendor-IOCTLs
    public const uint IOCTL_SYNA_ERASE_DATABASE = 0x00442028;             // fn=0x80A -> OnEraseDatabase (In: NULL/0, Out: NULL/0)
    public const uint IOCTL_SYNA_GET_DB_ALL_RECORDS_COUNT = 0x0044202C;   // fn=0x80B -> OnGetDatabaseAllRecordsCount (In: NULL/0, Out: 8 B)
    public const uint IOCTL_SYNA_STORAGE_QUERY = 0x00442030;              // fn=0x80C -> OnStorageQuery (In: 0x50 B, Out: 0x78 B)
    public const uint IOCTL_SYNA_DELETE_FINGER = 0x00442034;              // fn=0x80D -> OnDeleteFinger (In: 0x50 B, Out: 8 B)
    public const uint IOCTL_SYNA_GET_COMMON_DATA = 0x00442038;            // fn=0x80E -> OnGetCommonData
    public const uint IOCTL_SYNA_RESET_OWNERSHIP = 0x00442040;            // fn=0x810 -> OnResetOwnership (Experten-Fallback!)

    public const int DELETE_FINGER_INPUT_SIZE = 0x50; // 76 B WINBIO_IDENTITY + 1 B SubFactor + 3 B Padding
    public const int STANDARD_RESPONSE_SIZE = 8;      // WINBIO_RESET_RESPONSE / Storage-Antwort

    /// <summary>
    /// Hardware-IDs aus synaWudfBioUsbUwpOne.inf (kensington-123).
    /// Nur für diese Geräte werden die kensington-123 Vendor-IOCTLs freigegeben.
    /// </summary>
    public static readonly string[] SupportedSyna123VidPids =
    [
        "VID_047D&PID_8054", // Kensington VeriMark IT Fingerprint Key
        "VID_06CB&PID_00D6"  // Synaptics OEM-Variante (identische INF)
    ];

    public static bool IsSyna123Supported(string instanceOrHardwareId)
    {
        if (string.IsNullOrWhiteSpace(instanceOrHardwareId))
            return false;
        return SupportedSyna123VidPids.Any(id =>
            instanceOrHardwareId.Contains(id, StringComparison.OrdinalIgnoreCase));
    }

    public static string ClassifyModel(string instanceOrHardwareId, out bool supports123, out string note)
    {
        supports123 = false;
        if (instanceOrHardwareId.Contains("VID_047D&PID_8054", StringComparison.OrdinalIgnoreCase))
        {
            supports123 = true;
            note = "Voll unterstützt (VeriMark IT / kensington-123 Vendor-IOCTLs aktiv)";
            return "Kensington VeriMark IT Fingerprint Key";
        }
        if (instanceOrHardwareId.Contains("VID_06CB&PID_00D6", StringComparison.OrdinalIgnoreCase))
        {
            supports123 = true;
            note = "Voll unterstützt (kensington-123 kompatibel)";
            return "Synaptics VeriMark IT (OEM)";
        }
        if (instanceOrHardwareId.Contains("VID_047D&PID_00F2", StringComparison.OrdinalIgnoreCase) ||
            instanceOrHardwareId.Contains("VID_06CB&PID_00DE", StringComparison.OrdinalIgnoreCase))
        {
            note = "VeriMark DT erkannt (kensington-132). Nur WinBio-Standardfunktionen aktiv; keine 123-IOCTLs.";
            return "Kensington VeriMark DT Fingerprint Key";
        }
        if (instanceOrHardwareId.Contains("VID_06CB&PID_0088", StringComparison.OrdinalIgnoreCase))
        {
            note = "Älterer VeriMark erkannt (kensington-066). Nur WinBio-Standardfunktionen aktiv; keine 123-IOCTLs.";
            return "Kensington VeriMark Fingerprint Key";
        }

        note = "Unbekanntes WBF-Gerät. Nur sichere WinBio-Standardfunktionen aktiv; keine Vendor-IOCTLs.";
        return "Unbekannter Fingerabdruckleser";
    }

    /// <summary>
    /// Baut den exakt 80 Byte (0x50) großen Eingabepuffer für OnDeleteFinger (0x00442034).
    /// Layout aus synaFpAdapter123.dll @ 0xae90..0xaf3a:
    /// [0x00..0x4B] WINBIO_IDENTITY (76 Bytes)
    /// [0x4C]       SubFactor (1 Byte)
    /// [0x4D..0x4F] Padding (3 Bytes, 0x00)
    /// </summary>
    public static byte[] BuildDeleteFingerInput(WinBioNative.WINBIO_IDENTITY identity, byte subFactor)
    {
        byte[] idBytes = identity.ToBytes();
        if (idBytes.Length != 76)
            throw new InvalidOperationException($"WINBIO_IDENTITY muss 76 Bytes sein, war aber {idBytes.Length}.");

        byte[] payload = new byte[DELETE_FINGER_INPUT_SIZE];
        Buffer.BlockCopy(idBytes, 0, payload, 0, 76);
        payload[0x4C] = subFactor;
        return payload;
    }

    /// <summary>
    /// Interpretiert eine 8-Byte-Antwort von OnGetDatabaseAllRecordsCount (0x0044202C) transparent.
    /// Gibt beide uint32-Werte und den plausibelsten Record-Count zurück.
    /// </summary>
    public static (uint d0, uint d1, int? count, string interpretation) ParseAllRecordsCount(byte[] buf, uint bytesReturned)
    {
        uint d0 = bytesReturned >= 4 && buf.Length >= 4 ? BitConverter.ToUInt32(buf, 0) : 0;
        uint d1 = bytesReturned >= 8 && buf.Length >= 8 ? BitConverter.ToUInt32(buf, 4) : 0;

        if (bytesReturned == 4)
        {
            return (d0, 0, d0 <= 1000 ? (int)d0 : null, $"4-Byte-Antwort: Count = {d0}");
        }

        if (bytesReturned >= 8)
        {
            // Fall A: [0..3] = HRESULT (z.B. 0 = S_OK oder 0x8009xxxx), [4..7] = Count
            if (d0 == 0 && d1 <= 100)
                return (d0, d1, (int)d1, $"[0..3]=0x{d0:X8} (OK), [4..7]=Count={d1}");

            // Fall B: [0..3] = Count (0..100), [4..7] = HRESULT (0) oder Zusatzwert
            if (d0 <= 100 && d1 == 0)
                return (d0, d1, (int)d0, $"[0..3]=Count={d0}, [4..7]=0x{d1:X8}");

            // Fall C: [0..3] = PayloadSize (z.B. 8), [4..7] = Count (0..100)
            if (d0 == 8 && d1 <= 100)
                return (d0, d1, (int)d1, $"[0..3]=PayloadSize={d0}, [4..7]=Count={d1}");

            // Fall D: [0..3] = Count (0..100), [4..7] = andere Metadaten
            if (d0 <= 100)
                return (d0, d1, (int)d0, $"[0..3]={d0} (0x{d0:X8}), [4..7]={d1} (0x{d1:X8})");

            // HRESULT-Fehlercode in d0 oder d1?
            if ((d0 & 0x80000000) != 0)
                return (d0, d1, null, $"Fehler-HRESULT in [0..3]: {WinBioNative.FormatHResult(unchecked((int)d0))}");
            if ((d1 & 0x80000000) != 0)
                return (d0, d1, null, $"Fehler-HRESULT in [4..7]: {WinBioNative.FormatHResult(unchecked((int)d1))}");
        }

        return (d0, d1, null, $"Unbekanntes Format: {bytesReturned} Bytes, d0=0x{d0:X8}, d1=0x{d1:X8}");
    }
}
