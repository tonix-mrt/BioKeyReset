using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using VeriMarkManager.Models;
using VeriMarkManager.Native;

namespace VeriMarkManager.Services;

public sealed class WinBioService
{
    private readonly Action<LogLevel, string> _log;

    public WinBioService(Action<LogLevel, string> log)
    {
        _log = log;
    }

    public List<WinBioNative.WINBIO_UNIT_SCHEMA> EnumUnits()
    {
        var list = new List<WinBioNative.WINBIO_UNIT_SCHEMA>();
        int hr = WinBioNative.WinBioEnumBiometricUnits(
            WinBioNative.WINBIO_TYPE_FINGERPRINT,
            out IntPtr arrayPtr,
            out IntPtr countPtr);

        if (hr != WinBioNative.S_OK)
        {
            _log(LogLevel.Warning, $"WinBioEnumBiometricUnits: {WinBioNative.FormatHResult(hr)}");
            return list;
        }

        try
        {
            int count = countPtr.ToInt32();
            int size = Marshal.SizeOf<WinBioNative.WINBIO_UNIT_SCHEMA>();
            for (int i = 0; i < count; i++)
            {
                IntPtr itemPtr = IntPtr.Add(arrayPtr, i * size);
                list.Add(Marshal.PtrToStructure<WinBioNative.WINBIO_UNIT_SCHEMA>(itemPtr));
            }
        }
        finally
        {
            if (arrayPtr != IntPtr.Zero)
                WinBioNative.WinBioFree(arrayPtr);
        }

        return list;
    }

    public List<DatabaseRecordInfo> EnumDatabases()
    {
        var list = new List<DatabaseRecordInfo>();
        int hr = WinBioNative.WinBioEnumDatabases(
            WinBioNative.WINBIO_TYPE_FINGERPRINT,
            out IntPtr arrayPtr,
            out IntPtr countPtr);

        if (hr != WinBioNative.S_OK)
        {
            _log(LogLevel.Debug, $"WinBioEnumDatabases: {WinBioNative.FormatHResult(hr)}");
            return list;
        }

        try
        {
            int count = countPtr.ToInt32();
            int size = Marshal.SizeOf<WinBioNative.WINBIO_STORAGE_SCHEMA>();
            for (int i = 0; i < count; i++)
            {
                IntPtr itemPtr = IntPtr.Add(arrayPtr, i * size);
                var schema = Marshal.PtrToStructure<WinBioNative.WINBIO_STORAGE_SCHEMA>(itemPtr);
                list.Add(new DatabaseRecordInfo
                {
                    DatabaseId = schema.DatabaseId,
                    Attributes = schema.Attributes,
                    FilePath = schema.FilePath ?? string.Empty,
                    FileExists = !string.IsNullOrEmpty(schema.FilePath) && File.Exists(schema.FilePath)
                });
            }
        }
        finally
        {
            if (arrayPtr != IntPtr.Zero)
                WinBioNative.WinBioFree(arrayPtr);
        }

        return list;
    }

    public (List<EnrolledFingerItem> items, string? error) EnumCurrentUserEnrollments(uint unitId)
    {
        var items = new List<EnrolledFingerItem>();
        var sid = WindowsIdentity.GetCurrent().User;
        if (sid is null)
            return (items, "Aktuelle Benutzer-SID konnte nicht ermittelt werden.");

        byte[] sidBytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(sidBytes, 0);
        var identity = WinBioNative.WINBIO_IDENTITY.FromSidBytes(sidBytes);

        int hr = WinBioNative.WinBioOpenSession(
            WinBioNative.WINBIO_TYPE_FINGERPRINT,
            WinBioNative.WINBIO_POOL_SYSTEM,
            WinBioNative.WINBIO_FLAG_DEFAULT,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero,
            out uint session);

        if (hr != WinBioNative.S_OK)
        {
            string msg = WinBioNative.FormatHResult(hr);
            _log(LogLevel.Warning, $"WinBioOpenSession: {msg}");
            return (items, msg);
        }

        try
        {
            hr = WinBioNative.WinBioEnumEnrollments(
                session,
                unitId,
                ref identity,
                out IntPtr subPtr,
                out IntPtr subCountPtr);

            if (hr == WinBioNative.WINBIO_E_UNKNOWN_ID || hr == WinBioNative.WINBIO_E_DATABASE_NO_RESULTS)
            {
                return (items, null);
            }

            if (hr != WinBioNative.S_OK)
            {
                string msg = WinBioNative.FormatHResult(hr);
                _log(LogLevel.Warning, $"WinBioEnumEnrollments(Unit {unitId}): {msg}");
                return (items, msg);
            }

            try
            {
                int count = subCountPtr.ToInt32();
                byte[] subs = new byte[count];
                if (count > 0)
                    Marshal.Copy(subPtr, subs, 0, count);

                foreach (byte sf in subs)
                {
                    items.Add(new EnrolledFingerItem
                    {
                        UnitId = unitId,
                        SubFactor = sf,
                        FingerName = WinBioNative.GetSubFactorName(sf),
                        AccountSid = sid.Value,
                        IsCurrentUser = true,
                        Source = "Windows Hello"
                    });
                }
            }
            finally
            {
                if (subPtr != IntPtr.Zero)
                    WinBioNative.WinBioFree(subPtr);
            }

            return (items, null);
        }
        finally
        {
            WinBioNative.WinBioCloseSession(session);
        }
    }

    public (bool ok, string message) DeleteCurrentUserFinger(uint unitId, byte subFactor)
    {
        var sid = WindowsIdentity.GetCurrent().User;
        if (sid is null)
            return (false, "Aktuelle Benutzer-SID nicht verfügbar.");

        byte[] sidBytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(sidBytes, 0);
        var identity = WinBioNative.WINBIO_IDENTITY.FromSidBytes(sidBytes);

        int hr = WinBioNative.WinBioOpenSession(
            WinBioNative.WINBIO_TYPE_FINGERPRINT,
            WinBioNative.WINBIO_POOL_SYSTEM,
            WinBioNative.WINBIO_FLAG_DEFAULT,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero,
            out uint session);

        if (hr != WinBioNative.S_OK)
            return (false, $"WinBioOpenSession: {WinBioNative.FormatHResult(hr)}");

        try
        {
            hr = WinBioNative.WinBioDeleteTemplate(session, unitId, ref identity, subFactor);
            if (hr == WinBioNative.S_OK)
                return (true, $"{WinBioNative.GetSubFactorName(subFactor)} wurde gelöscht.");

            return (false, WinBioNative.FormatHResult(hr));
        }
        finally
        {
            WinBioNative.WinBioCloseSession(session);
        }
    }

    public WinBioNative.WINBIO_IDENTITY GetCurrentUserIdentity()
    {
        var sid = WindowsIdentity.GetCurrent().User
            ?? throw new InvalidOperationException("Aktuelle Benutzer-SID nicht verfügbar.");
        byte[] sidBytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(sidBytes, 0);
        return WinBioNative.WINBIO_IDENTITY.FromSidBytes(sidBytes);
    }

    public (bool matched, bool canceled, string message, uint? unitId, byte? subFactor) IdentifyFinger(CancellationToken ct)
    {
        int hr = WinBioNative.WinBioOpenSession(
            WinBioNative.WINBIO_TYPE_FINGERPRINT,
            WinBioNative.WINBIO_POOL_SYSTEM,
            WinBioNative.WINBIO_FLAG_DEFAULT,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero,
            out uint session);

        if (hr != WinBioNative.S_OK)
            return (false, false, $"WinBioOpenSession: {WinBioNative.FormatHResult(hr)}", null, null);

        using var reg = ct.Register(() => WinBioNative.WinBioCancel(session));
        try
        {
            hr = WinBioNative.WinBioIdentify(session, out uint unitId, out _, out byte subFactor, out uint reject);
            if (hr == WinBioNative.S_OK)
            {
                return (true, false,
                    $"Erkannt: {WinBioNative.GetSubFactorName(subFactor)} (Unit #{unitId}, Slot 0x{subFactor:X2})",
                    unitId, subFactor);
            }
            if (hr == WinBioNative.WINBIO_E_CANCELED || ct.IsCancellationRequested)
            {
                return (false, true, "Finger-Test abgebrochen.", null, null);
            }
            return (false, false, $"{WinBioNative.FormatHResult(hr)} (RejectDetail={reject})", null, null);
        }
        finally
        {
            WinBioNative.WinBioCloseSession(session);
        }
    }
}
