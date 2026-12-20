using System.Runtime.InteropServices;

namespace VeriMarkManager.Native;

public static class WinBioNative
{
    private const string Dll = "winbio.dll";

    // Biometric types
    public const uint WINBIO_TYPE_FINGERPRINT = 0x00000008;

    // Pool types
    public const uint WINBIO_POOL_SYSTEM = 1;
    public const uint WINBIO_POOL_PRIVATE = 2;

    // Session flags
    public const uint WINBIO_FLAG_DEFAULT = 0x00000000;
    public const uint WINBIO_FLAG_BASIC = 0x00010000;
    public const uint WINBIO_FLAG_ADVANCED = 0x00020000;

    // Identity types
    public const uint WINBIO_ID_TYPE_NULL = 0;
    public const uint WINBIO_ID_TYPE_WILDCARD = 1;
    public const uint WINBIO_ID_TYPE_GUID = 2;
    public const uint WINBIO_ID_TYPE_SID = 3;

    // Common HRESULTs
    public const int S_OK = 0;
    public const int WINBIO_E_UNSUPPORTED_FACTOR = unchecked((int)0x80098001);
    public const int WINBIO_E_INVALID_UNIT = unchecked((int)0x80098002);
    public const int WINBIO_E_UNKNOWN_ID = unchecked((int)0x80098003);
    public const int WINBIO_E_CANCELED = unchecked((int)0x80098004);
    public const int WINBIO_E_NO_MATCH = unchecked((int)0x80098005);
    public const int WINBIO_E_CAPTURE_ABORTED = unchecked((int)0x80098006);
    public const int WINBIO_E_ENROLLMENT_IN_PROGRESS = unchecked((int)0x80098007);
    public const int WINBIO_E_BAD_CAPTURE = unchecked((int)0x80098008);
    public const int WINBIO_E_INVALID_CONTROL_CODE = unchecked((int)0x80098009);
    public const int WINBIO_E_DATA_COLLECTION_IN_PROGRESS = unchecked((int)0x8009800B);
    public const int WINBIO_E_UNSUPPORTED_DATA_FORMAT = unchecked((int)0x8009800C);
    public const int WINBIO_E_UNSUPPORTED_DATA_TYPE = unchecked((int)0x8009800D);
    public const int WINBIO_E_UNSUPPORTED_PURPOSE = unchecked((int)0x8009800E);
    public const int WINBIO_E_INVALID_DEVICE_STATE = unchecked((int)0x8009800F);
    public const int WINBIO_E_DEVICE_BUSY = unchecked((int)0x80098010);
    public const int WINBIO_E_DATABASE_CANT_CREATE = unchecked((int)0x80098011);
    public const int WINBIO_E_DATABASE_CANT_OPEN = unchecked((int)0x80098012);
    public const int WINBIO_E_DATABASE_CANT_CLOSE = unchecked((int)0x80098013);
    public const int WINBIO_E_DATABASE_CANT_ERASE = unchecked((int)0x80098014);
    public const int WINBIO_E_DATABASE_CANT_FIND = unchecked((int)0x80098015);
    public const int WINBIO_E_DATABASE_ALREADY_EXISTS = unchecked((int)0x80098016);
    public const int WINBIO_E_DATABASE_FULL = unchecked((int)0x80098018);
    public const int WINBIO_E_DATABASE_LOCKED = unchecked((int)0x80098019);
    public const int WINBIO_E_DATABASE_CORRUPTED = unchecked((int)0x8009801A);
    public const int WINBIO_E_DATABASE_NO_SUCH_RECORD = unchecked((int)0x8009801B);
    public const int WINBIO_E_DUPLICATE_ENROLLMENT = unchecked((int)0x8009801C);
    public const int WINBIO_E_DATABASE_READ_ERROR = unchecked((int)0x8009801D);
    public const int WINBIO_E_DATABASE_WRITE_ERROR = unchecked((int)0x8009801E);
    public const int WINBIO_E_DATABASE_NO_RESULTS = unchecked((int)0x8009801F);
    public const int WINBIO_E_DATABASE_NO_MORE_RECORDS = unchecked((int)0x80098020);
    public const int WINBIO_E_DATABASE_EOF = unchecked((int)0x80098021);
    public const int WINBIO_E_DATABASE_BAD_INDEX_VECTOR = unchecked((int)0x80098024);
    public const int WINBIO_E_CONFIGURATION_FAILURE = unchecked((int)0x80098027);
    public const int WINBIO_E_NO_PREBOOT_IDENTITY = unchecked((int)0x8009802F);
    public const int WINBIO_E_WINLOGON_DISABLED = unchecked((int)0x80098032);
    public const int WINBIO_E_INCORRECT_SENSOR_POOL = unchecked((int)0x80098035);
    public const int WINBIO_E_DEADLOCK_DETECTED = unchecked((int)0x80098038);
    public const int WINBIO_E_NO_MORE_RECORDS = unchecked((int)0x80098020);
    public const int WINBIO_E_POLICY_PROTECTION_UNAVAILABLE = unchecked((int)0x8009803F);
    public const int E_ACCESSDENIED = unchecked((int)0x80070005);
    public const int E_INVALIDARG = unchecked((int)0x80070057);
    public const int E_POINTER = unchecked((int)0x80004003);

    public const int WINBIO_SECURITY_SID_MAX_SIZE = 68;

    // Total size MUST be 76 bytes (0x4C)
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public unsafe struct WINBIO_IDENTITY
    {
        public uint Type;
        public uint SidSize;
        public fixed byte SidData[WINBIO_SECURITY_SID_MAX_SIZE];

        public static WINBIO_IDENTITY FromSidBytes(byte[] sidBytes)
        {
            if (sidBytes.Length > WINBIO_SECURITY_SID_MAX_SIZE)
                throw new ArgumentException($"SID zu lang ({sidBytes.Length} > {WINBIO_SECURITY_SID_MAX_SIZE} Bytes).");

            WINBIO_IDENTITY id = new()
            {
                Type = WINBIO_ID_TYPE_SID,
                SidSize = (uint)sidBytes.Length
            };
            for (int i = 0; i < sidBytes.Length; i++)
            {
                id.SidData[i] = sidBytes[i];
            }
            return id;
        }

        public static WINBIO_IDENTITY Wildcard()
        {
            return new WINBIO_IDENTITY
            {
                Type = WINBIO_ID_TYPE_WILDCARD,
                SidSize = 0
            };
        }

        public byte[] ToBytes()
        {
            int size = Marshal.SizeOf<WINBIO_IDENTITY>();
            byte[] buf = new byte[size];
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(this, ptr, false);
                Marshal.Copy(ptr, buf, 0, size);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
            return buf;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINBIO_VERSION
    {
        public uint MajorVersion;
        public uint MinorVersion;
        public override string ToString() => $"{MajorVersion}.{MinorVersion}";
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WINBIO_UNIT_SCHEMA
    {
        public uint UnitId;
        public uint PoolType;
        public uint BiometricFactor;
        public uint SensorSubType;
        public uint Capabilities;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string DeviceInstanceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Description;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Manufacturer;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Model;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string SerialNumber;
        public WINBIO_VERSION FirmwareVersion;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WINBIO_STORAGE_SCHEMA
    {
        public uint BiometricFactor;
        public Guid DatabaseId;
        public Guid DataFormat;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string FilePath;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string ConnectionString;
    }

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    public static extern int WinBioOpenSession(
        uint Factor,
        uint PoolType,
        uint Flags,
        IntPtr UnitArray,
        IntPtr UnitCount,
        IntPtr DatabaseId,
        out uint SessionHandle);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    public static extern int WinBioCloseSession(uint SessionHandle);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    public static extern int WinBioEnumBiometricUnits(
        uint Factor,
        out IntPtr UnitSchemaArray,
        out IntPtr UnitCount);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    public static extern int WinBioEnumDatabases(
        uint Factor,
        out IntPtr StorageSchemaArray,
        out IntPtr StorageCount);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    public static extern int WinBioEnumEnrollments(
        uint SessionHandle,
        uint UnitId,
        ref WINBIO_IDENTITY Identity,
        out IntPtr SubFactorArray,
        out IntPtr SubFactorCount);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    public static extern int WinBioDeleteTemplate(
        uint SessionHandle,
        uint UnitId,
        ref WINBIO_IDENTITY Identity,
        byte SubFactor);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    public static extern int WinBioIdentify(
        uint SessionHandle,
        out uint UnitId,
        out WINBIO_IDENTITY Identity,
        out byte SubFactor,
        out uint RejectDetail);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    public static extern int WinBioCancel(uint SessionHandle);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    public static extern int WinBioFree(IntPtr Address);

    public static string FormatHResult(int hr) => hr switch
    {
        S_OK => "S_OK (0x00000000) – Erfolgreich",
        WINBIO_E_DATABASE_FULL => "WINBIO_E_DATABASE_FULL (0x80098018) – Fingerabdruck-Datenbank ist voll",
        WINBIO_E_DATABASE_NO_RESULTS => "WINBIO_E_DATABASE_NO_RESULTS (0x8009801F) – Keine Einträge gefunden",
        WINBIO_E_DATABASE_NO_MORE_RECORDS => "WINBIO_E_DATABASE_NO_MORE_RECORDS (0x80098020) – Keine weiteren Einträge",
        WINBIO_E_DATABASE_NO_SUCH_RECORD => "WINBIO_E_DATABASE_NO_SUCH_RECORD (0x8009801B) – Eintrag nicht vorhanden",
        WINBIO_E_DATABASE_CORRUPTED => "WINBIO_E_DATABASE_CORRUPTED (0x8009801A) – Datenbank beschädigt",
        WINBIO_E_DATABASE_CANT_OPEN => "WINBIO_E_DATABASE_CANT_OPEN (0x80098012) – Datenbank kann nicht geöffnet werden",
        WINBIO_E_DATABASE_CANT_ERASE => "WINBIO_E_DATABASE_CANT_ERASE (0x80098014) – Datenbank kann nicht gelöscht werden",
        WINBIO_E_DATABASE_LOCKED => "WINBIO_E_DATABASE_LOCKED (0x80098019) – Datenbank ist gesperrt",
        WINBIO_E_DEVICE_BUSY => "WINBIO_E_DEVICE_BUSY (0x80098010) – Gerät ist belegt",
        WINBIO_E_INVALID_DEVICE_STATE => "WINBIO_E_INVALID_DEVICE_STATE (0x8009800F) – Ungültiger Gerätezustand",
        WINBIO_E_INVALID_UNIT => "WINBIO_E_INVALID_UNIT (0x80098002) – Ungültige Biometrie-Einheit",
        WINBIO_E_UNKNOWN_ID => "WINBIO_E_UNKNOWN_ID (0x80098003) – Unbekannte Identität",
        WINBIO_E_CANCELED => "WINBIO_E_CANCELED (0x80098004) – Vorgang abgebrochen",
        WINBIO_E_NO_MATCH => "WINBIO_E_NO_MATCH (0x80098005) – Fingerabdruck wurde nicht erkannt",
        WINBIO_E_BAD_CAPTURE => "WINBIO_E_BAD_CAPTURE (0x80098008) – Scan fehlgeschlagen (nochmal versuchen)",
        WINBIO_E_CAPTURE_ABORTED => "WINBIO_E_CAPTURE_ABORTED (0x80098006) – Aufnahme abgebrochen",
        WINBIO_E_INVALID_CONTROL_CODE => "WINBIO_E_INVALID_CONTROL_CODE (0x80098009) – Ungültiger Control-Code",
        WINBIO_E_CONFIGURATION_FAILURE => "WINBIO_E_CONFIGURATION_FAILURE (0x80098027) – Konfigurationsfehler",
        E_ACCESSDENIED => "E_ACCESSDENIED (0x80070005) – Zugriff verweigert (Administratorrechte erforderlich)",
        E_INVALIDARG => "E_INVALIDARG (0x80070057) – Ungültiger Parameter",
        E_POINTER => "E_POINTER (0x80004003) – Ungültiger Zeiger",
        _ => $"HRESULT 0x{hr:X8}"
    };

    public static string GetSubFactorName(byte subFactor) => subFactor switch
    {
        0x01 => "Rechter Daumen",
        0x02 => "Rechter Zeigefinger",
        0x03 => "Rechter Mittelfinger",
        0x04 => "Rechter Ringfinger",
        0x05 => "Rechter kleiner Finger",
        0x06 => "Linker Daumen",
        0x07 => "Linker Zeigefinger",
        0x08 => "Linker Mittelfinger",
        0x09 => "Linker Ringfinger",
        0x0A => "Linker kleiner Finger",
        0xF5 => "Beliebiger Finger (Wildcard)",
        _ => $"Finger-Slot 0x{subFactor:X2}"
    };
}
