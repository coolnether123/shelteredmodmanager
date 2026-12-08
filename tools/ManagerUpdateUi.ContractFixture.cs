using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public sealed partial class ManagerTimingDesktop
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);

    public static void VerifyDelayedUpgradeImport(string updater, string current, string stage, string backup)
    {
        var manager = Path.Combine(current, "Manager.exe");
        string name = "SmmUpdateTest-" + Guid.NewGuid().ToString("N");
        IntPtr desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0xC7, IntPtr.Zero);
        if (desktop == IntPtr.Zero)
            throw new Win32Exception();

        var startup = new StartupInfo { Size = (uint)Marshal.SizeOf(typeof(StartupInfo)), Desktop = name };
        var arguments = new StringBuilder(string.Format(
            "\"{0}\" --parent-pid 0 --current \"{1}\" --staged \"{2}\" --backup \"{3}\" --restart \"{4}\" --restart-on-rollback false",
            updater, current, stage, backup, manager));
        ProcessInfo launched;
        try
        {
            if (!CreateProcessWithArguments(updater, arguments, IntPtr.Zero, IntPtr.Zero, false, 0x08000000,
                IntPtr.Zero, Path.GetDirectoryName(updater), ref startup, out launched))
                throw new Win32Exception();
            CloseHandle(launched.Thread);
            try
            {
                IntPtr dialog = FindImportDialog(desktop, manager, launched.Process);
                // Cross r5's old 30-second deadline with a real unanswered dialog.
                Thread.Sleep(TimeSpan.FromSeconds(32));
                if (!IsWindowVisible(dialog))
                    throw new InvalidOperationException("The updater killed Manager while the import question was open.");
                if (WaitForSingleObject(launched.Process, 0) != 0 ||
                    ReadUpdaterExitCode(launched.Process) != 0 || !Directory.Exists(backup))
                    throw new InvalidOperationException("The updater did not accept a pending import decision as healthy.");
            }
            finally
            {
                // Terminate only the private fixture executable, identified by its full path.
                foreach (Process candidate in Process.GetProcessesByName("Manager"))
                using (candidate)
                {
                    if (IsFixtureManager(candidate, manager))
                    {
                        candidate.Kill();
                        candidate.WaitForExit();
                    }
                }
                if (WaitForSingleObject(launched.Process, 0) != 0)
                    WaitForSingleObject(launched.Process, 5000);
                CloseHandle(launched.Process);
            }
        }
        finally
        {
            CloseDesktop(desktop);
        }
    }

    private static bool IsFixtureManager(Process process, string executable)
    {
        try
        {
            return string.Equals(process.MainModule.FileName, executable, StringComparison.OrdinalIgnoreCase);
        }
        catch (InvalidOperationException) { return false; }
        catch (Win32Exception) { return false; }
    }

    private static uint ReadUpdaterExitCode(IntPtr updater)
    {
        uint exitCode;
        if (!GetExitCodeProcess(updater, out exitCode))
            throw new Win32Exception();
        return exitCode;
    }

    private static IntPtr FindImportDialog(IntPtr desktop, string executable, IntPtr updater)
    {
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TimeSpan.FromMinutes(1))
        {
            IntPtr dialog = IntPtr.Zero;
            EnumDesktopWindows(desktop, delegate(IntPtr window, IntPtr unused)
            {
                var title = new StringBuilder(256);
                GetWindowText(window, title, title.Capacity);
                if (title.ToString() != "Import from Sheltered Mod Manager 1.2.2" || !IsWindowVisible(window))
                    return true;
                uint pid;
                GetWindowThreadProcessId(window, out pid);
                using (var process = Process.GetProcessById((int)pid))
                {
                    if (!IsFixtureManager(process, executable)) return true;
                    dialog = window;
                    return false;
                }
            }, IntPtr.Zero);
            if (dialog != IntPtr.Zero) return dialog;
            if (WaitForSingleObject(updater, 0) == 0)
            {
                uint exitCode = ReadUpdaterExitCode(updater);
                if (exitCode != 0)
                    throw new InvalidOperationException("The RC6 updater exited before showing the import question: " + exitCode);
            }
            Thread.Sleep(100);
        }
        throw new InvalidOperationException("The private desktop never showed the RC6 import question.");
    }
}
