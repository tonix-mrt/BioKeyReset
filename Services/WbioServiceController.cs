using System.Runtime.InteropServices;
using VeriMarkManager.Native;

namespace VeriMarkManager.Services;

public sealed class WbioServiceController
{
    public const string ServiceName = "WbioSrvc";

    public (bool ok, uint state, string text) GetStatus()
    {
        IntPtr scm = AdvApi32Native.OpenSCManagerW(null, null, AdvApi32Native.SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero)
            return (false, 0, $"SCM-Fehler ({Marshal.GetLastWin32Error()})");

        try
        {
            IntPtr svc = AdvApi32Native.OpenServiceW(scm, ServiceName, AdvApi32Native.SERVICE_QUERY_STATUS);
            if (svc == IntPtr.Zero)
                return (false, 0, $"Dienst nicht gefunden ({Marshal.GetLastWin32Error()})");

            try
            {
                if (!AdvApi32Native.QueryServiceStatus(svc, out var status))
                    return (false, 0, $"Status-Fehler ({Marshal.GetLastWin32Error()})");

                return (true, status.dwCurrentState, AdvApi32Native.StateToGerman(status.dwCurrentState));
            }
            finally
            {
                AdvApi32Native.CloseServiceHandle(svc);
            }
        }
        finally
        {
            AdvApi32Native.CloseServiceHandle(scm);
        }
    }

    public (bool ok, bool wasRunning, string message) EnsureStopped(int timeoutMs = 15000)
    {
        IntPtr scm = AdvApi32Native.OpenSCManagerW(null, null, AdvApi32Native.SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero)
            return (false, false, $"OpenSCManager fehlgeschlagen (Win32 {Marshal.GetLastWin32Error()}). Läuft die App als Administrator?");

        try
        {
            IntPtr svc = AdvApi32Native.OpenServiceW(scm, ServiceName,
                AdvApi32Native.SERVICE_QUERY_STATUS | AdvApi32Native.SERVICE_STOP);
            if (svc == IntPtr.Zero)
                return (false, false, $"OpenService({ServiceName}) fehlgeschlagen (Win32 {Marshal.GetLastWin32Error()}).");

            try
            {
                if (!AdvApi32Native.QueryServiceStatus(svc, out var status))
                    return (false, false, $"QueryServiceStatus fehlgeschlagen (Win32 {Marshal.GetLastWin32Error()}).");

                if (status.dwCurrentState == AdvApi32Native.SERVICE_STOPPED)
                    return (true, false, "WbioSrvc war bereits gestoppt.");

                bool wasRunning = status.dwCurrentState is AdvApi32Native.SERVICE_RUNNING or AdvApi32Native.SERVICE_START_PENDING;

                if (status.dwCurrentState != AdvApi32Native.SERVICE_STOP_PENDING)
                {
                    if (!AdvApi32Native.ControlService(svc, AdvApi32Native.SERVICE_CONTROL_STOP, out _))
                    {
                        int err = Marshal.GetLastWin32Error();
                        if (err != AdvApi32Native.ERROR_SERVICE_NOT_ACTIVE)
                            return (false, wasRunning, $"Stoppen von WbioSrvc fehlgeschlagen (Win32 {err}).");
                        return (true, false, "WbioSrvc ist nicht aktiv.");
                    }
                }

                var deadline = Environment.TickCount64 + timeoutMs;
                while (Environment.TickCount64 < deadline)
                {
                    Thread.Sleep(200);
                    if (AdvApi32Native.QueryServiceStatus(svc, out status) &&
                        status.dwCurrentState == AdvApi32Native.SERVICE_STOPPED)
                    {
                        return (true, wasRunning, "WbioSrvc sauber gestoppt.");
                    }
                }

                return (false, wasRunning, $"Zeitüberschreitung beim Stoppen von WbioSrvc (aktuell: {AdvApi32Native.StateToGerman(status.dwCurrentState)}).");
            }
            finally
            {
                AdvApi32Native.CloseServiceHandle(svc);
            }
        }
        finally
        {
            AdvApi32Native.CloseServiceHandle(scm);
        }
    }

    public (bool ok, string message) EnsureStarted(int timeoutMs = 15000)
    {
        IntPtr scm = AdvApi32Native.OpenSCManagerW(null, null, AdvApi32Native.SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero)
            return (false, $"OpenSCManager fehlgeschlagen (Win32 {Marshal.GetLastWin32Error()}).");

        try
        {
            IntPtr svc = AdvApi32Native.OpenServiceW(scm, ServiceName,
                AdvApi32Native.SERVICE_QUERY_STATUS | AdvApi32Native.SERVICE_START);
            if (svc == IntPtr.Zero)
                return (false, $"OpenService({ServiceName}) fehlgeschlagen (Win32 {Marshal.GetLastWin32Error()}).");

            try
            {
                if (!AdvApi32Native.QueryServiceStatus(svc, out var status))
                    return (false, $"QueryServiceStatus fehlgeschlagen (Win32 {Marshal.GetLastWin32Error()}).");

                if (status.dwCurrentState == AdvApi32Native.SERVICE_RUNNING)
                    return (true, "WbioSrvc läuft bereits.");

                if (status.dwCurrentState != AdvApi32Native.SERVICE_START_PENDING)
                {
                    if (!AdvApi32Native.StartServiceW(svc, 0, IntPtr.Zero))
                    {
                        int err = Marshal.GetLastWin32Error();
                        if (err != AdvApi32Native.ERROR_SERVICE_ALREADY_RUNNING)
                            return (false, $"Starten von WbioSrvc fehlgeschlagen (Win32 {err}).");
                    }
                }

                var deadline = Environment.TickCount64 + timeoutMs;
                while (Environment.TickCount64 < deadline)
                {
                    Thread.Sleep(200);
                    if (AdvApi32Native.QueryServiceStatus(svc, out status) &&
                        status.dwCurrentState == AdvApi32Native.SERVICE_RUNNING)
                    {
                        return (true, "WbioSrvc läuft wieder.");
                    }
                }

                return (false, $"Zeitüberschreitung beim Starten von WbioSrvc (aktuell: {AdvApi32Native.StateToGerman(status.dwCurrentState)}).");
            }
            finally
            {
                AdvApi32Native.CloseServiceHandle(svc);
            }
        }
        finally
        {
            AdvApi32Native.CloseServiceHandle(scm);
        }
    }
}
