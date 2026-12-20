using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using VeriMarkManager.Models;
using VeriMarkManager.Native;

namespace VeriMarkManager.Services;

public sealed class DeviceDiscoveryService
{
    private static readonly Regex VidPidRegex = new(@"VID_[0-9A-F]{4}&PID_[0-9A-F]{4}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public List<BiometricDeviceInfo> EnumerateReaders()
    {
        var result = new List<BiometricDeviceInfo>();
        Guid guid = SetupApiNative.GUID_DEVINTERFACE_BIOMETRIC_READER;

        IntPtr hDevInfo = SetupApiNative.SetupDiGetClassDevsW(
            ref guid,
            null,
            IntPtr.Zero,
            SetupApiNative.DIGCF_PRESENT | SetupApiNative.DIGCF_DEVICEINTERFACE);

        if (hDevInfo == Kernel32Native.INVALID_HANDLE_VALUE || hDevInfo == IntPtr.Zero)
            return result;

        try
        {
            uint index = 0;
            while (true)
            {
                var ifData = new SetupApiNative.SP_DEVICE_INTERFACE_DATA
                {
                    cbSize = (uint)Marshal.SizeOf<SetupApiNative.SP_DEVICE_INTERFACE_DATA>()
                };

                if (!SetupApiNative.SetupDiEnumDeviceInterfaces(hDevInfo, IntPtr.Zero, ref guid, index, ref ifData))
                    break;

                index++;

                var devInfoData = new SetupApiNative.SP_DEVINFO_DATA
                {
                    cbSize = (uint)Marshal.SizeOf<SetupApiNative.SP_DEVINFO_DATA>()
                };

                SetupApiNative.SetupDiGetDeviceInterfaceDetailW(
                    hDevInfo, ref ifData, IntPtr.Zero, 0, out uint reqSize, ref devInfoData);

                if (reqSize == 0)
                    continue;

                IntPtr detailBuf = Marshal.AllocHGlobal((int)reqSize);
                try
                {
                    // cbSize für SP_DEVICE_INTERFACE_DETAIL_DATA_W ist unter x64 immer 8
                    Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);

                    if (!SetupApiNative.SetupDiGetDeviceInterfaceDetailW(
                        hDevInfo, ref ifData, detailBuf, reqSize, out _, ref devInfoData))
                    {
                        continue;
                    }

                    string devicePath = Marshal.PtrToStringUni(IntPtr.Add(detailBuf, 4)) ?? string.Empty;
                    string instanceId = GetInstanceId(hDevInfo, ref devInfoData);
                    string hardwareId = GetRegistryPropertyString(hDevInfo, ref devInfoData, SetupApiNative.SPDRP_HARDWAREID);
                    string friendly = GetRegistryPropertyString(hDevInfo, ref devInfoData, SetupApiNative.SPDRP_FRIENDLYNAME);
                    string desc = GetRegistryPropertyString(hDevInfo, ref devInfoData, SetupApiNative.SPDRP_DEVICEDESC);
                    string mfg = GetRegistryPropertyString(hDevInfo, ref devInfoData, SetupApiNative.SPDRP_MFG);

                    string drvVer = GetDevicePropertyString(hDevInfo, ref devInfoData, SetupApiNative.DEVPKEY_Device_DriverVersion);
                    string drvProv = GetDevicePropertyString(hDevInfo, ref devInfoData, SetupApiNative.DEVPKEY_Device_DriverProvider);
                    string drvInf = GetDevicePropertyString(hDevInfo, ref devInfoData, SetupApiNative.DEVPKEY_Device_DriverInfPath);
                    string drvDesc = GetDevicePropertyString(hDevInfo, ref devInfoData, SetupApiNative.DEVPKEY_Device_DriverDesc);

                    string idForMatch = !string.IsNullOrEmpty(instanceId) ? instanceId : hardwareId;
                    string modelFamily = SynapticsIoctls.ClassifyModel(idForMatch, out bool supports123, out string note);

                    var match = VidPidRegex.Match(idForMatch);
                    string vidPid = match.Success ? match.Value.ToUpperInvariant() : "—";

                    string serial = "—";
                    int lastSlash = instanceId.LastIndexOf('\\');
                    if (lastSlash >= 0 && lastSlash + 1 < instanceId.Length)
                    {
                        serial = instanceId[(lastSlash + 1)..];
                    }

                    string display = FirstNonEmpty(friendly, drvDesc, desc, modelFamily);

                    result.Add(new BiometricDeviceInfo
                    {
                        DisplayName = display,
                        DevicePath = devicePath,
                        InstanceId = instanceId,
                        HardwareId = hardwareId,
                        VidPid = vidPid,
                        SerialNumber = serial,
                        Manufacturer = FirstNonEmpty(mfg, drvProv, "—"),
                        DriverProvider = FirstNonEmpty(drvProv, "—"),
                        DriverVersion = FirstNonEmpty(drvVer, "—"),
                        DriverInf = FirstNonEmpty(drvInf, "—"),
                        SupportsSyna123Ioctls = supports123,
                        CompatibilityNote = note,
                        ModelFamily = modelFamily
                    });
                }
                finally
                {
                    Marshal.FreeHGlobal(detailBuf);
                }
            }
        }
        finally
        {
            SetupApiNative.SetupDiDestroyDeviceInfoList(hDevInfo);
        }

        // VeriMark IT / unterstützte Geräte zuerst sortieren
        return result
            .OrderByDescending(d => d.SupportsSyna123Ioctls)
            .ThenBy(d => d.DisplayName)
            .ToList();
    }

    private static string GetInstanceId(IntPtr hDevInfo, ref SetupApiNative.SP_DEVINFO_DATA devInfoData)
    {
        SetupApiNative.SetupDiGetDeviceInstanceIdW(hDevInfo, ref devInfoData, IntPtr.Zero, 0, out uint reqChars);
        if (reqChars == 0)
            return string.Empty;

        IntPtr buf = Marshal.AllocHGlobal((int)(reqChars * 2));
        try
        {
            if (SetupApiNative.SetupDiGetDeviceInstanceIdW(hDevInfo, ref devInfoData, buf, reqChars, out _))
                return Marshal.PtrToStringUni(buf) ?? string.Empty;
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
        return string.Empty;
    }

    private static string GetRegistryPropertyString(IntPtr hDevInfo, ref SetupApiNative.SP_DEVINFO_DATA devInfoData, uint property)
    {
        SetupApiNative.SetupDiGetDeviceRegistryPropertyW(hDevInfo, ref devInfoData, property, out _, null, 0, out uint reqSize);
        if (reqSize == 0)
            return string.Empty;

        byte[] buf = new byte[reqSize];
        if (!SetupApiNative.SetupDiGetDeviceRegistryPropertyW(hDevInfo, ref devInfoData, property, out _, buf, reqSize, out _))
            return string.Empty;

        string s = Encoding.Unicode.GetString(buf).TrimEnd('\0');
        // Bei MULTI_SZ ersten Eintrag nehmen
        int nul = s.IndexOf('\0');
        return nul >= 0 ? s[..nul] : s;
    }

    private static string GetDevicePropertyString(IntPtr hDevInfo, ref SetupApiNative.SP_DEVINFO_DATA devInfoData, SetupApiNative.DEVPROPKEY key)
    {
        SetupApiNative.SetupDiGetDevicePropertyW(hDevInfo, ref devInfoData, ref key, out _, null, 0, out uint reqSize, 0);
        if (reqSize == 0)
            return string.Empty;

        byte[] buf = new byte[reqSize];
        if (!SetupApiNative.SetupDiGetDevicePropertyW(hDevInfo, ref devInfoData, ref key, out _, buf, reqSize, out _, 0))
            return string.Empty;

        return Encoding.Unicode.GetString(buf).TrimEnd('\0');
    }

    private static string FirstNonEmpty(params string[] values)
        => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;
}
