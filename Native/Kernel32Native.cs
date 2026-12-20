using System.Runtime.InteropServices;

namespace VeriMarkManager.Native;

public static class Kernel32Native
{
    private const string Dll = "kernel32.dll";

    public const uint GENERIC_READ = 0x80000000;
    public const uint GENERIC_WRITE = 0x40000000;
    public const uint FILE_SHARE_READ = 0x00000001;
    public const uint FILE_SHARE_WRITE = 0x00000002;
    public const uint OPEN_EXISTING = 3;
    public const uint FILE_FLAG_OVERLAPPED = 0x40000000;

    public const uint ERROR_IO_PENDING = 997;
    public const uint ERROR_ACCESS_DENIED = 5;
    public const uint ERROR_SHARING_VIOLATION = 32;
    public const uint WAIT_OBJECT_0 = 0x00000000;
    public const uint WAIT_TIMEOUT = 0x00000102;

    public static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);

    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport(Dll, SetLastError = true)]
    public static extern bool CloseHandle(IntPtr hObject);

    [DllImport(Dll, SetLastError = true)]
    public static extern IntPtr CreateEventW(
        IntPtr lpEventAttributes,
        bool bManualReset,
        bool bInitialState,
        string? lpName);

    [DllImport(Dll, SetLastError = true)]
    public static extern bool DeviceIoControl(
        IntPtr hDevice,
        uint dwIoControlCode,
        byte[]? lpInBuffer,
        uint nInBufferSize,
        byte[]? lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        ref NativeOverlapped lpOverlapped);

    [DllImport(Dll, SetLastError = true)]
    public static extern bool GetOverlappedResult(
        IntPtr hFile,
        ref NativeOverlapped lpOverlapped,
        out uint lpNumberOfBytesTransferred,
        bool bWait);

    [DllImport(Dll, SetLastError = true)]
    public static extern bool CancelIoEx(IntPtr hFile, ref NativeOverlapped lpOverlapped);

    [DllImport(Dll, SetLastError = true)]
    public static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);
}
