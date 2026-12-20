using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using VeriMarkManager.Models;
using VeriMarkManager.Native;
using VeriMarkManager.Services;

namespace VeriMarkManager.Diagnostics;

public static class SelfTestRunner
{
    public static (bool ok, string report) RunAll()
    {
        var sb = new StringBuilder();
        bool allOk = true;

        void Check(string name, bool condition, string detail)
        {
            sb.AppendLine($"{(condition ? "[PASS]" : "[FAIL]")} {name}: {detail}");
            if (!condition) allOk = false;
        }

        // 1. Struct-Größen
        int idSize = Marshal.SizeOf<WinBioNative.WINBIO_IDENTITY>();
        Check("WINBIO_IDENTITY size", idSize == 76, $"{idSize} Bytes (erwartet 76)");

        // 2. Exakte CTL_CODEs gegen CTL_CODE()-Formel
        Check("IOCTL_BIOMETRIC_RESET",
            SynapticsIoctls.IOCTL_BIOMETRIC_RESET == SynapticsIoctls.CtlCode(0x44, 0x002, 0, 0),
            $"0x{SynapticsIoctls.IOCTL_BIOMETRIC_RESET:X8}");
        Check("IOCTL_SYNA_ERASE_DATABASE",
            SynapticsIoctls.IOCTL_SYNA_ERASE_DATABASE == SynapticsIoctls.CtlCode(0x44, 0x80A, 0, 0),
            $"0x{SynapticsIoctls.IOCTL_SYNA_ERASE_DATABASE:X8}");
        Check("IOCTL_SYNA_GET_DB_ALL_RECORDS_COUNT",
            SynapticsIoctls.IOCTL_SYNA_GET_DB_ALL_RECORDS_COUNT == SynapticsIoctls.CtlCode(0x44, 0x80B, 0, 0),
            $"0x{SynapticsIoctls.IOCTL_SYNA_GET_DB_ALL_RECORDS_COUNT:X8}");
        Check("IOCTL_SYNA_STORAGE_QUERY",
            SynapticsIoctls.IOCTL_SYNA_STORAGE_QUERY == SynapticsIoctls.CtlCode(0x44, 0x80C, 0, 0),
            $"0x{SynapticsIoctls.IOCTL_SYNA_STORAGE_QUERY:X8}");
        Check("IOCTL_SYNA_DELETE_FINGER",
            SynapticsIoctls.IOCTL_SYNA_DELETE_FINGER == SynapticsIoctls.CtlCode(0x44, 0x80D, 0, 0),
            $"0x{SynapticsIoctls.IOCTL_SYNA_DELETE_FINGER:X8}");
        Check("IOCTL_SYNA_RESET_OWNERSHIP",
            SynapticsIoctls.IOCTL_SYNA_RESET_OWNERSHIP == SynapticsIoctls.CtlCode(0x44, 0x810, 0, 0),
            $"0x{SynapticsIoctls.IOCTL_SYNA_RESET_OWNERSHIP:X8}");

        // 3. DeleteFinger-Payload-Layout (0x50 Bytes, SubFactor @ 0x4C)
        var sid = WindowsIdentity.GetCurrent().User!;
        byte[] sidBytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(sidBytes, 0);
        var identity = WinBioNative.WINBIO_IDENTITY.FromSidBytes(sidBytes);
        byte[] delBuf = SynapticsIoctls.BuildDeleteFingerInput(identity, 0x02);
        Check("DeleteFinger payload size", delBuf.Length == 0x50, $"{delBuf.Length} Bytes (erwartet 80)");
        Check("DeleteFinger SubFactor offset", delBuf[0x4C] == 0x02 && delBuf[0x4D] == 0 && delBuf[0x4E] == 0 && delBuf[0x4F] == 0,
            $"buf[0x4C]=0x{delBuf[0x4C]:X2}, pad=0");
        Check("DeleteFinger identity Type=SID", BitConverter.ToUInt32(delBuf, 0) == WinBioNative.WINBIO_ID_TYPE_SID,
            $"Type={BitConverter.ToUInt32(delBuf, 0)}");

        // 4. VID/PID Whitelist
        Check("Whitelist VeriMark IT (047D:8054)", SynapticsIoctls.IsSyna123Supported(@"USB\VID_047D&PID_8054\8C34748DB807"), "erlaubt");
        Check("Whitelist OEM (06CB:00D6)", SynapticsIoctls.IsSyna123Supported(@"USB\VID_06CB&PID_00D6\1234"), "erlaubt");
        Check("Blacklist VeriMark DT (047D:00F2)", !SynapticsIoctls.IsSyna123Supported(@"USB\VID_047D&PID_00F2&MI_01\1234"), "gesperrt");
        Check("Blacklist VeriMark alt (06CB:0088)", !SynapticsIoctls.IsSyna123Supported(@"USB\VID_06CB&PID_0088\1234"), "gesperrt");

        // 5. SubFactor Mapping & Error Mapping
        Check("SubFactor 0x02", WinBioNative.GetSubFactorName(0x02) == "Rechter Zeigefinger", WinBioNative.GetSubFactorName(0x02));
        Check("Error DATABASE_FULL", WinBioNative.FormatHResult(WinBioNative.WINBIO_E_DATABASE_FULL).Contains("voll"),
            WinBioNative.FormatHResult(WinBioNative.WINBIO_E_DATABASE_FULL));

        sb.AppendLine();
        sb.AppendLine(allOk ? "SELF-TEST OK" : "SELF-TEST FEHLGESCHLAGEN");
        return (allOk, sb.ToString());
    }

    /// <summary>
    /// Rein lesender Check (keine Reset-/Löschbefehle!).
    /// </summary>
    public static string RunReadOnlyProbe()
    {
        var sb = new StringBuilder();
        var discovery = new DeviceDiscoveryService();
        var readers = discovery.EnumerateReaders();
        sb.AppendLine($"Gefundene Biometrie-Geräte: {readers.Count}");
        foreach (var r in readers)
        {
            sb.AppendLine($"  - {r.DisplayName} | {r.VidPid} | Driver={r.DriverVersion} ({r.DriverInf}) | Syna123={r.SupportsSyna123Ioctls}");
            sb.AppendLine($"    Path: {r.DevicePath}");
        }

        var wbio = new WbioServiceController();
        var (ok, _, text) = wbio.GetStatus();
        sb.AppendLine($"WbioSrvc: {(ok ? text : "Fehler: " + text)}");

        return sb.ToString();
    }
}
