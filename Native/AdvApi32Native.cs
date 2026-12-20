using System.Runtime.InteropServices;

namespace VeriMarkManager.Native;

public static class AdvApi32Native
{
    private const string Dll = "advapi32.dll";

    public const uint SC_MANAGER_CONNECT = 0x0001;
    public const uint SERVICE_QUERY_STATUS = 0x0004;
    public const uint SERVICE_START = 0x0010;
    public const uint SERVICE_STOP = 0x0020;
    public const uint SERVICE_CONTROL_STOP = 0x00000001;

    public const uint SERVICE_STOPPED = 0x00000001;
    public const uint SERVICE_START_PENDING = 0x00000002;
    public const uint SERVICE_STOP_PENDING = 0x00000003;
    public const uint SERVICE_RUNNING = 0x00000004;

    public const int ERROR_SERVICE_ALREADY_RUNNING = 1056;
    public const int ERROR_SERVICE_NOT_ACTIVE = 1062;

    [StructLayout(LayoutKind.Sequential)]
    public struct SERVICE_STATUS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
    }

    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr OpenSCManagerW(
        string? lpMachineName,
        string? lpDatabaseName,
        uint dwDesiredAccess);

    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr OpenServiceW(
        IntPtr hSCManager,
        string lpServiceName,
        uint dwDesiredAccess);

    [DllImport(Dll, SetLastError = true)]
    public static extern bool QueryServiceStatus(
        IntPtr hService,
        out SERVICE_STATUS lpServiceStatus);

    [DllImport(Dll, SetLastError = true)]
    public static extern bool ControlService(
        IntPtr hService,
        uint dwControl,
        out SERVICE_STATUS lpServiceStatus);

    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool StartServiceW(
        IntPtr hService,
        uint dwNumServiceArgs,
        IntPtr lpServiceArgVectors);

    [DllImport(Dll, SetLastError = true)]
    public static extern bool CloseServiceHandle(IntPtr hSCObject);

    public static string StateToGerman(uint state) => state switch
    {
        SERVICE_STOPPED => "Gestoppt",
        SERVICE_START_PENDING => "Wird gestartet…",
        SERVICE_STOP_PENDING => "Wird gestoppt…",
        SERVICE_RUNNING => "Läuft",
        _ => $"Status {state}"
    };
}
