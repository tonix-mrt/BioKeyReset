namespace VeriMarkManager.Models;

public enum LogLevel
{
    Info,
    Success,
    Warning,
    Error,
    Debug
}

public sealed class LogEntry
{
    public DateTime Timestamp { get; init; } = DateTime.Now;
    public LogLevel Level { get; init; }
    public string Message { get; init; } = string.Empty;

    public string LevelTag => Level switch
    {
        LogLevel.Info => "INFO",
        LogLevel.Success => "OK",
        LogLevel.Warning => "WARN",
        LogLevel.Error => "ERR",
        LogLevel.Debug => "HEX",
        _ => "INFO"
    };

    public string Formatted => $"[{Timestamp:HH:mm:ss}] [{LevelTag}] {Message}";
}

public sealed class BiometricDeviceInfo
{
    public string DisplayName { get; init; } = "Unbekanntes Biometrie-Gerät";
    public string DevicePath { get; init; } = string.Empty;
    public string InstanceId { get; init; } = string.Empty;
    public string HardwareId { get; init; } = string.Empty;
    public string VidPid { get; init; } = string.Empty;
    public string SerialNumber { get; init; } = "—";
    public string Manufacturer { get; init; } = "—";
    public string DriverProvider { get; init; } = "—";
    public string DriverVersion { get; init; } = "—";
    public string DriverInf { get; init; } = "—";
    public uint? WinBioUnitId { get; set; }
    public string FirmwareVersion { get; set; } = "—";
    public bool SupportsSyna123Ioctls { get; init; }
    public string CompatibilityNote { get; init; } = string.Empty;
    public string ModelFamily { get; init; } = "Generisches WBF-Gerät";
}

public sealed class EnrolledFingerItem
{
    public uint UnitId { get; init; }
    public byte SubFactor { get; init; }
    public string FingerName { get; init; } = string.Empty;
    public string AccountSid { get; init; } = string.Empty;
    public bool IsCurrentUser { get; init; }
    public string Source { get; init; } = "Windows Hello";
}

public sealed class IoctlResult
{
    public bool Success { get; init; }
    public uint IoctlCode { get; init; }
    public int Win32Error { get; init; }
    public uint BytesReturned { get; init; }
    public byte[] OutputBytes { get; init; } = Array.Empty<byte>();
    public string ErrorMessage { get; init; } = string.Empty;

    public string OutputHex => OutputBytes.Length == 0
        ? "(leer)"
        : BitConverter.ToString(OutputBytes, 0, (int)Math.Min(OutputBytes.Length, Math.Max(BytesReturned, (uint)OutputBytes.Length))).Replace("-", " ");
}

public sealed class ChipCountResult
{
    public bool Success { get; init; }
    public int? RecordCount { get; init; }
    public uint RawDword0 { get; init; }
    public uint RawDword1 { get; init; }
    public string RawHex { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string ErrorMessage { get; init; } = string.Empty;
}

public sealed class DatabaseRecordInfo
{
    public Guid DatabaseId { get; init; }
    public uint Attributes { get; init; }
    public string FilePath { get; init; } = string.Empty;
    public bool FileExists { get; init; }
}
