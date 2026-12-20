using System.Runtime.InteropServices;
using VeriMarkManager.Models;
using VeriMarkManager.Native;

namespace VeriMarkManager.Services;

public sealed class SynapticsIoctlService
{
    private readonly WbioServiceController _wbioController;
    private readonly Action<LogLevel, string> _log;

    public SynapticsIoctlService(WbioServiceController wbioController, Action<LogLevel, string> log)
    {
        _wbioController = wbioController;
        _log = log;
    }

    /// <summary>
    /// Führt eine direkte IOCTL-Operation exklusiv am Gerät aus.
    /// WbioSrvc wird wegen HKR,,"Exclusive"=1 vorher sauber gestoppt und im finally-Block wieder gestartet.
    /// </summary>
    public T ExecuteExclusive<T>(string devicePath, bool restartServiceAfter, Func<IntPtr, T> action)
    {
        if (string.IsNullOrWhiteSpace(devicePath))
            throw new InvalidOperationException("Kein Gerätepfad vorhanden.");

        var (stopOk, wasRunning, stopMsg) = _wbioController.EnsureStopped();
        if (!stopOk)
            throw new InvalidOperationException(stopMsg);

        _log(LogLevel.Debug, stopMsg);

        IntPtr hDevice = Kernel32Native.INVALID_HANDLE_VALUE;
        try
        {
            // Kurze Pause, damit UMDF das exklusive Handle vollständig freigibt
            if (wasRunning)
                Thread.Sleep(300);

            hDevice = OpenDeviceWithRetry(devicePath);
            if (hDevice == Kernel32Native.INVALID_HANDLE_VALUE)
            {
                int err = Marshal.GetLastWin32Error();
                throw new InvalidOperationException(ExplainOpenError(err));
            }

            return action(hDevice);
        }
        finally
        {
            if (hDevice != Kernel32Native.INVALID_HANDLE_VALUE && hDevice != IntPtr.Zero)
            {
                Kernel32Native.CloseHandle(hDevice);
            }

            if (restartServiceAfter)
            {
                Thread.Sleep(200);
                var (startOk, startMsg) = _wbioController.EnsureStarted();
                _log(startOk ? LogLevel.Debug : LogLevel.Warning, startMsg);
            }
        }
    }

    public ChipCountResult GetAllRecordsCount(BiometricDeviceInfo device)
    {
        if (!device.SupportsSyna123Ioctls)
        {
            return new ChipCountResult
            {
                Success = false,
                ErrorMessage = "Dieses Gerät unterstützt den kensington-123 IOCTL 0x0044202C nicht."
            };
        }

        try
        {
            return ExecuteExclusive(device.DevicePath, restartServiceAfter: true, hDevice =>
                QueryAllRecordsCountOnHandle(hDevice));
        }
        catch (Exception ex)
        {
            return new ChipCountResult
            {
                Success = false,
                ErrorMessage = ex.Message
            };
        }
    }

    public ChipCountResult QueryAllRecordsCountOnHandle(IntPtr hDevice)
    {
        _log(LogLevel.Debug, $"Sende IOCTL 0x{SynapticsIoctls.IOCTL_SYNA_GET_DB_ALL_RECORDS_COUNT:X8} (OnGetDatabaseAllRecordsCount)…");
        var res = SendIoctl(hDevice, SynapticsIoctls.IOCTL_SYNA_GET_DB_ALL_RECORDS_COUNT, null, SynapticsIoctls.STANDARD_RESPONSE_SIZE, 8000);
        if (!res.Success)
        {
            _log(LogLevel.Warning, $"OnGetDatabaseAllRecordsCount fehlgeschlagen: {res.ErrorMessage}");
            return new ChipCountResult
            {
                Success = false,
                ErrorMessage = res.ErrorMessage,
                RawHex = res.OutputHex
            };
        }

        var (d0, d1, count, interpretation) = SynapticsIoctls.ParseAllRecordsCount(res.OutputBytes, res.BytesReturned);
        _log(LogLevel.Debug, $"Antwort ({res.BytesReturned} B): {res.OutputHex} → {interpretation}");

        return new ChipCountResult
        {
            Success = true,
            RecordCount = count,
            RawDword0 = d0,
            RawDword1 = d1,
            RawHex = res.OutputHex,
            Summary = interpretation
        };
    }

    public IoctlResult SoftResetSensor(BiometricDeviceInfo device)
    {
        _log(LogLevel.Info, "Führe Sensor Soft-Reset (IOCTL 0x00440008 / OnReset) aus…");
        return ExecuteExclusive(device.DevicePath, restartServiceAfter: true, hDevice =>
        {
            var res = SendIoctl(hDevice, SynapticsIoctls.IOCTL_BIOMETRIC_RESET, null, SynapticsIoctls.STANDARD_RESPONSE_SIZE, 15000);
            LogIoctlResult("OnReset (0x00440008)", res);
            return res;
        });
    }

    public (IoctlResult eraseResult, ChipCountResult? verifyCount) EraseDatabase(BiometricDeviceInfo device)
    {
        if (!device.SupportsSyna123Ioctls)
            throw new InvalidOperationException("OnEraseDatabase (0x00442028) ist nur für VeriMark IT (kensington-123) freigegeben.");

        _log(LogLevel.Info, "Lösche komplette On-Chip-Fingerabdruckdatenbank (IOCTL 0x00442028 / OnEraseDatabase)…");

        return ExecuteExclusive(device.DevicePath, restartServiceAfter: true, hDevice =>
        {
            // Exakt wie synaFpAdapter123.dll @ 0x9c40: In=NULL/0, Out=NULL/0
            var res = SendIoctl(hDevice, SynapticsIoctls.IOCTL_SYNA_ERASE_DATABASE, null, 0, 20000);
            LogIoctlResult("OnEraseDatabase (0x00442028)", res);

            ChipCountResult? verify = null;
            if (res.Success)
            {
                Thread.Sleep(400);
                verify = QueryAllRecordsCountOnHandle(hDevice);
            }

            return (res, verify);
        });
    }

    public IoctlResult DeleteFingerDirect(BiometricDeviceInfo device, WinBioNative.WINBIO_IDENTITY identity, byte subFactor)
    {
        if (!device.SupportsSyna123Ioctls)
            throw new InvalidOperationException("OnDeleteFinger (0x00442034) ist nur für VeriMark IT (kensington-123) freigegeben.");

        byte[] input = SynapticsIoctls.BuildDeleteFingerInput(identity, subFactor);
        _log(LogLevel.Info, $"Lösche Finger-Slot 0x{subFactor:X2} direkt via Treiber (0x00442034)…");

        return ExecuteExclusive(device.DevicePath, restartServiceAfter: true, hDevice =>
        {
            var res = SendIoctl(hDevice, SynapticsIoctls.IOCTL_SYNA_DELETE_FINGER, input, SynapticsIoctls.STANDARD_RESPONSE_SIZE, 10000);
            LogIoctlResult("OnDeleteFinger (0x00442034)", res);
            return res;
        });
    }

    public IoctlResult ResetOwnership(BiometricDeviceInfo device)
    {
        if (!device.SupportsSyna123Ioctls)
            throw new InvalidOperationException("OnResetOwnership (0x00442040) ist nur für VeriMark IT (kensington-123) freigegeben.");

        _log(LogLevel.Warning, "Starte Experten-Reset: OnResetOwnership (IOCTL 0x00442040)…");

        return ExecuteExclusive(device.DevicePath, restartServiceAfter: true, hDevice =>
        {
            var res = SendIoctl(hDevice, SynapticsIoctls.IOCTL_SYNA_RESET_OWNERSHIP, null, SynapticsIoctls.STANDARD_RESPONSE_SIZE, 25000);
            if (!res.Success && res.Win32Error is 87 or 122 or 1784) // INVALID_PARAMETER / INSUFFICIENT_BUFFER / INVALID_USER_BUFFER
            {
                _log(LogLevel.Debug, $"Retry OnResetOwnership mit Out=0 B (Grund: Win32 {res.Win32Error})…");
                res = SendIoctl(hDevice, SynapticsIoctls.IOCTL_SYNA_RESET_OWNERSHIP, null, 0, 25000);
            }
            LogIoctlResult("OnResetOwnership (0x00442040)", res);
            return res;
        });
    }

    private void LogIoctlResult(string name, IoctlResult res)
    {
        if (res.Success)
        {
            string extra = res.BytesReturned > 0 ? $" | {res.BytesReturned} B: {res.OutputHex}" : " | 0 Bytes zurück";
            _log(LogLevel.Success, $"{name} erfolgreich{extra}");
        }
        else
        {
            _log(LogLevel.Error, $"{name} fehlgeschlagen: {res.ErrorMessage}");
        }
    }

    private static IntPtr OpenDeviceWithRetry(string devicePath)
    {
        IntPtr h = Kernel32Native.INVALID_HANDLE_VALUE;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            h = Kernel32Native.CreateFileW(
                devicePath,
                Kernel32Native.GENERIC_READ | Kernel32Native.GENERIC_WRITE,
                Kernel32Native.FILE_SHARE_READ | Kernel32Native.FILE_SHARE_WRITE,
                IntPtr.Zero,
                Kernel32Native.OPEN_EXISTING,
                Kernel32Native.FILE_FLAG_OVERLAPPED,
                IntPtr.Zero);

            if (h != Kernel32Native.INVALID_HANDLE_VALUE)
                return h;

            int err = Marshal.GetLastWin32Error();
            if (err != Kernel32Native.ERROR_SHARING_VIOLATION)
                break;

            Thread.Sleep(350);
        }
        return h;
    }

    private static IoctlResult SendIoctl(IntPtr hDevice, uint ioctlCode, byte[]? input, int outBufferSize, uint timeoutMs)
    {
        IntPtr hEvent = Kernel32Native.CreateEventW(IntPtr.Zero, true, false, null);
        if (hEvent == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            return Fail(ioctlCode, err, $"CreateEvent fehlgeschlagen (Win32 {err}).");
        }

        try
        {
            byte[]? outBuf = outBufferSize > 0 ? new byte[outBufferSize] : null;
            var overlapped = new NativeOverlapped { EventHandle = hEvent };

            bool ok = Kernel32Native.DeviceIoControl(
                hDevice,
                ioctlCode,
                input,
                (uint)(input?.Length ?? 0),
                outBuf,
                (uint)(outBuf?.Length ?? 0),
                out uint bytesReturned,
                ref overlapped);

            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                if (err != Kernel32Native.ERROR_IO_PENDING)
                {
                    return Fail(ioctlCode, err, ExplainWin32Error(err));
                }

                uint wait = Kernel32Native.WaitForSingleObject(hEvent, timeoutMs);
                if (wait == Kernel32Native.WAIT_TIMEOUT)
                {
                    Kernel32Native.CancelIoEx(hDevice, ref overlapped);
                    return Fail(ioctlCode, 1460, $"Zeitüberschreitung nach {timeoutMs / 1000} s.");
                }
                if (wait != Kernel32Native.WAIT_OBJECT_0)
                {
                    int wErr = Marshal.GetLastWin32Error();
                    return Fail(ioctlCode, wErr, $"WaitForSingleObject fehlgeschlagen (Win32 {wErr}).");
                }

                if (!Kernel32Native.GetOverlappedResult(hDevice, ref overlapped, out bytesReturned, false))
                {
                    int ovErr = Marshal.GetLastWin32Error();
                    return Fail(ioctlCode, ovErr, ExplainWin32Error(ovErr));
                }
            }

            byte[] returned = outBuf is null || bytesReturned == 0
                ? Array.Empty<byte>()
                : outBuf.Take((int)Math.Min(bytesReturned, (uint)outBuf.Length)).ToArray();

            return new IoctlResult
            {
                Success = true,
                IoctlCode = ioctlCode,
                BytesReturned = bytesReturned,
                OutputBytes = returned
            };
        }
        finally
        {
            Kernel32Native.CloseHandle(hEvent);
        }
    }

    private static IoctlResult Fail(uint code, int err, string msg) => new()
    {
        Success = false,
        IoctlCode = code,
        Win32Error = err,
        ErrorMessage = $"{msg} (Win32 {err} / 0x{err:X})"
    };

    private static string ExplainOpenError(int err) => err switch
    {
        (int)Kernel32Native.ERROR_ACCESS_DENIED =>
            "Zugriff verweigert beim Öffnen des Sticks (Win32 5). Bitte die App als Administrator starten.",
        (int)Kernel32Native.ERROR_SHARING_VIOLATION =>
            "Der Stick ist noch exklusiv belegt (Win32 32). Schließe die Windows-Einstellungen oder andere Biometrie-Apps und versuche es erneut.",
        2 or 3 =>
            $"Gerätepfad nicht gefunden (Win32 {err}). Prüfe, ob der USB-Stick fest steckt.",
        _ =>
            $"Gerät konnte nicht geöffnet werden (Win32 {err})."
    };

    private static string ExplainWin32Error(int err) => err switch
    {
        1 => "Funktion vom Treiber nicht unterstützt (ERROR_INVALID_FUNCTION).",
        5 => "Zugriff verweigert (ERROR_ACCESS_DENIED).",
        21 => "Gerät ist nicht bereit (ERROR_NOT_READY).",
        31 => "Ein am System angeschlossenes Gerät funktioniert nicht (ERROR_GEN_FAILURE).",
        87 => "Ungültiger Parameter (ERROR_INVALID_PARAMETER).",
        122 => "Ausgabepuffer zu klein (ERROR_INSUFFICIENT_BUFFER).",
        1167 => "Gerät ist nicht angeschlossen (ERROR_DEVICE_NOT_CONNECTED).",
        _ => new System.ComponentModel.Win32Exception(err).Message
    };
}
