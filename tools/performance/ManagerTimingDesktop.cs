using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

public sealed partial class ManagerTimingDesktop
{
    private static readonly string[] FixtureActions =
    {
        "Refresh saves", "Clear", "Fix load order", "Fix Order",
        "Updates", "Installed", "Discover"
    };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public uint Size;
        public string Reserved, Desktop, Title;
        public uint X, Y, XSize, YSize, XChars, YChars, Fill, Flags;
        public ushort ShowWindow, ReservedBytes;
        public IntPtr ReservedPointer, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public IntPtr Process, Thread;
        public uint ProcessId, ThreadId;
    }

    private delegate bool EnumWindow(IntPtr window, IntPtr unused);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr attributes);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll")]
    private static extern IntPtr GetThreadDesktop(uint thread);
    [DllImport("user32.dll")]
    private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")]
    private static extern bool EnumDesktopWindows(IntPtr desktop, EnumWindow callback, IntPtr unused);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder title, int capacity);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wparam, IntPtr lparam, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")]
    private static extern bool GetUpdateRect(IntPtr window, IntPtr rect, bool erase);
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(string executable, IntPtr commandLine, IntPtr processAttributes, IntPtr threadAttributes,
        bool inheritHandles, uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInfo info);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateProcessW", ExactSpelling = true)]
    private static extern bool CreateProcessWithArguments(string executable, StringBuilder commandLine,
        IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles, uint flags, IntPtr environment,
        string directory, ref StartupInfo startup, out ProcessInfo info);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr handle, uint exitCode);
    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    public sealed class Sample
    {
        public string Action { get; set; }
        public double? Milliseconds { get; set; }
        public string Observation { get; set; }
    }

    public static Sample[] Measure(string executable, int runs, int observationMs, bool firstSinceBoot, bool startupOnly,
        string tab, string button)
    {
        var samples = new List<Sample>();
        Exception failure = null;
        var observer = new Thread(delegate()
        {
            try { Run(executable, runs, observationMs, firstSinceBoot, startupOnly, tab, button, samples); }
            catch (Exception error) { failure = error; }
        });
        observer.SetApartmentState(ApartmentState.MTA);
        observer.Start();
        observer.Join();
        if (failure != null)
            samples.Add(new Sample { Action = "Harness", Observation = failure.ToString() });
        return samples.ToArray();
    }

    private static void Run(string executable, int runs, int observationMs, bool firstSinceBoot, bool startupOnly,
        string tab, string button, List<Sample> samples)
    {
        var name = "SmmTiming-" + Guid.NewGuid().ToString("N");
        var original = GetThreadDesktop(GetCurrentThreadId());
        // READOBJECTS | CREATEWINDOW | CREATEMENU | ENUMERATE | WRITEOBJECTS. No SWITCHDESKTOP permission.
        var desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0xC7, IntPtr.Zero);
        if (desktop == IntPtr.Zero)
            throw new Win32Exception();

        try
        {
            if (!SetThreadDesktop(desktop))
                throw new Win32Exception();

            bool observeActions = !startupOnly;
            for (int i = 0; i < runs; i++)
            {
                var startup = new StartupInfo { Size = (uint)Marshal.SizeOf(typeof(StartupInfo)), Desktop = name };
                ProcessInfo launched;
                var clock = Stopwatch.StartNew();
                if (!CreateProcess(executable, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, false, 0,
                    IntPtr.Zero, Path.GetDirectoryName(executable), ref startup, out launched))
                    throw new Win32Exception();

                try
                {
                    using (var process = Process.GetProcessById((int)launched.ProcessId))
                    {
                        try
                        {
                            string label = i != 0 ? "Manager warm start" :
                                firstSinceBoot ? "Manager first launch after reboot" : "Manager first launch (cache uncontrolled)";
                            var window = WaitForWindow(desktop, process, clock, observationMs);
                            samples.Add(new Sample { Action = label, Milliseconds = clock.Elapsed.TotalMilliseconds,
                                Observation = "Visible enabled main window; idle message queue; no pending main-window paint" });
                            if (observeActions)
                                observeActions = MeasureActions(desktop, window, process, observationMs, tab, button, samples);
                        }
                        catch (Exception error)
                        {
                            samples.Add(new Sample { Action = "Run " + (i + 1), Observation = error.Message });
                        }
                        finally
                        {
                            if (!process.HasExited)
                            {
                                if (!TerminateProcess(launched.Process, 0) && !process.HasExited)
                                    throw new Win32Exception();
                                if (WaitForSingleObject(launched.Process, 5000) != 0)
                                    throw new InvalidOperationException("The fixture Manager did not exit.");
                            }
                        }
                    }
                }
                finally
                {
                    CloseHandle(launched.Process);
                    CloseHandle(launched.Thread);
                }
            }
        }
        finally
        {
            SetThreadDesktop(original);
            CloseDesktop(desktop);
        }
    }

    private static bool MeasureActions(IntPtr desktop, IntPtr window, Process process, int timeoutMs,
        string tab, string button, List<Sample> samples)
    {
        var actionSamples = new ConcurrentQueue<Sample>();
        Exception failure = null;
        var automation = new Thread(delegate()
        {
            try
            {
                if (!SetThreadDesktop(desktop))
                    throw new Win32Exception();
                if (string.IsNullOrEmpty(tab) && string.IsNullOrEmpty(button))
                    MeasureTabs(window, process, timeoutMs, actionSamples.Enqueue);
                else
                    MeasureTarget(window, process, timeoutMs, tab, button, actionSamples.Enqueue);
            }
            catch (Exception error) { failure = error; }
        });
        automation.IsBackground = true;
        automation.SetApartmentState(ApartmentState.MTA);
        automation.Start();
        bool completed = automation.Join(timeoutMs);
        samples.AddRange(actionSamples.ToArray());
        if (!completed)
        {
            samples.Add(new Sample { Action = "UI Automation", Observation = "Action pass exceeded " + timeoutMs
                + " ms. Action measurement stopped for this batch." });
            return false;
        }
        if (failure == null) return true;
        samples.Add(new Sample { Action = "UI Automation", Observation = failure.ToString() });
        return false;
    }

    private static IntPtr WaitForWindow(IntPtr desktop, Process process, Stopwatch clock, int observationMs)
    {
        string observed = "";
        while (clock.ElapsedMilliseconds < observationMs && !process.HasExited)
        {
            IntPtr candidate = IntPtr.Zero;
            EnumDesktopWindows(desktop, delegate(IntPtr window, IntPtr unused)
            {
                uint pid;
                GetWindowThreadProcessId(window, out pid);
                if (pid != process.Id || !IsWindowVisible(window)) return true;
                var title = new StringBuilder(256);
                GetWindowText(window, title, title.Capacity);
                observed = title.ToString();
                if (!observed.StartsWith("Sheltered Mod Manager v", StringComparison.Ordinal)) return true;
                candidate = window;
                return false;
            }, IntPtr.Zero);

            if (candidate != IntPtr.Zero && IsWindowEnabled(candidate) && process.WaitForInputIdle(0) && Responsive(candidate))
                return candidate;
            Thread.Sleep(5);
        }
        throw new InvalidOperationException(process.HasExited
            ? "Manager exited before reaching the main window. Exit code " + process.ExitCode
            : "Main window readiness was not observed in " + observationMs + " ms. Last visible title: " + observed);
    }

    private static bool Responsive(IntPtr window)
    {
        IntPtr result;
        // WM_NULL checks the message pump. Actions are dispatched through UI Automation.
        return SendMessageTimeout(window, 0, IntPtr.Zero, IntPtr.Zero, 2, 10, out result) != IntPtr.Zero
            && !GetUpdateRect(window, IntPtr.Zero, false);
    }

    private static void MeasureTabs(IntPtr window, Process process, int observationMs, Action<Sample> record)
    {
        var root = AutomationElement.FromHandle(window);
        InventoryButtons(root, "Initial view", record);
        var tabs = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
        var actions = new List<string>();
        string initial = null;
        foreach (AutomationElement tab in tabs)
        {
            string name = tab.Current.Name;
            if (string.IsNullOrWhiteSpace(name)) continue;
            object selection;
            if (!tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out selection))
            {
                record(new Sample { Action = "Tab / " + name, Observation = "SelectionItemPattern unavailable" });
                continue;
            }
            try
            {
                if (((SelectionItemPattern)selection).Current.IsSelected) initial = name;
                else actions.Add(name);
            }
            catch (InvalidOperationException error)
            {
                record(new Sample { Action = "Tab / " + name, Observation = "Read initial selection: " + error.Message });
                actions.Add(name);
            }
        }

        if (initial != null && actions.Count > 0) actions.Add(initial);
        if (actions.Count == 0)
            record(new Sample { Action = "Tabs", Observation = "No selectable UI Automation tab items" });

        var settledTabs = new List<string>();
        foreach (string name in actions)
        {
            string label = "Tab / " + name;
            string stage = "Resolve selection pattern";
            try
            {
                var selection = FindTab(root, name);
                if (selection.Current.IsSelected) continue;
                stage = "Select";
                var clock = Stopwatch.StartNew();
                selection.Select();
                stage = "Observe selection";
                bool selected = false;
                while (clock.ElapsedMilliseconds < observationMs && !process.HasExited)
                {
                    if (selection.Current.IsSelected && Responsive(window))
                    {
                        selected = true;
                        record(new Sample { Action = label, Milliseconds = clock.Elapsed.TotalMilliseconds,
                            Observation = "Selection observed and main window responsive" });
                        settledTabs.Add(name);
                        InventoryButtons(root, label, record);
                        break;
                    }
                    Thread.Sleep(5);
                }
                if (!selected)
                    record(new Sample { Action = label, Observation = "Selection readiness was not observed" });
            }
            catch (InvalidOperationException error)
            {
                record(new Sample { Action = label, Observation = stage + ": " + error.Message });
            }
        }

        if (settledTabs.Count == 0)
            MeasureButtons(root, window, process, "Initial view", observationMs, record);
        foreach (string name in settledTabs)
        {
            var selection = FindTab(root, name);
            if (!selection.Current.IsSelected) selection.Select();
            if (selection.Current.IsSelected && Responsive(window))
                MeasureButtons(root, window, process, "Tab / " + name, observationMs, record);
        }
    }

    private static SelectionItemPattern FindTab(AutomationElement root, string name)
    {
        var tab = root.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem),
            new PropertyCondition(AutomationElement.NameProperty, name)));
        if (tab == null) throw new InvalidOperationException("Tab no longer exposed by the provider.");
        return (SelectionItemPattern)tab.GetCurrentPattern(SelectionItemPattern.Pattern);
    }

    private static void MeasureTarget(IntPtr window, Process process, int observationMs, string tab, string button,
        Action<Sample> record)
    {
        var root = AutomationElement.FromHandle(window);
        string label = "Initial view";
        if (!string.IsNullOrEmpty(tab))
        {
            label = "Tab / " + tab;
            var selection = FindTab(root, tab);
            if (selection.Current.IsSelected && string.IsNullOrEmpty(button))
            {
                var other = FindTab(root, tab == "Mod manager" ? "Game setup" : "Mod manager");
                other.Select();
                WaitForSelection(other, window, process, Stopwatch.StartNew(), observationMs);
                selection = FindTab(root, tab);
            }
            if (!selection.Current.IsSelected)
            {
                var clock = Stopwatch.StartNew();
                selection.Select();
                WaitForSelection(selection, window, process, clock, observationMs);
                record(new Sample { Action = label, Milliseconds = clock.Elapsed.TotalMilliseconds,
                    Observation = "Selection observed and main window responsive" });
            }
        }
        if (!string.IsNullOrEmpty(button))
        {
            string action = label + " / " + button;
            if (!MeasureButton(root, window, process, observationMs, button, action, record))
                record(new Sample { Action = action, Observation = "No completed invocation on the selected view" });
        }
    }

    private static void WaitForSelection(SelectionItemPattern selection, IntPtr window, Process process, Stopwatch clock, int observationMs)
    {
        while (clock.ElapsedMilliseconds < observationMs && !process.HasExited)
        {
            if (selection.Current.IsSelected && Responsive(window)) return;
            Thread.Sleep(5);
        }
        throw new TimeoutException("Selection readiness was not observed.");
    }

    private static void InventoryButtons(AutomationElement root, string label, Action<Sample> record)
    {
        var buttonType = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
        foreach (AutomationElement button in root.FindAll(TreeScope.Descendants, buttonType))
        {
            if (button.Current.IsOffscreen) continue;
            string name = button.Current.Name;
            if (string.IsNullOrWhiteSpace(name)) continue;
            record(new Sample { Action = label + " / " + name,
                Observation = button.Current.IsEnabled ? "Visible in fixture" : "Disabled in fixture" });
        }
    }

    private static void MeasureButtons(AutomationElement root, IntPtr window, Process process, string label,
        int observationMs, Action<Sample> record)
    {
        foreach (string name in FixtureActions)
            MeasureButton(root, window, process, observationMs, name, label + " / " + name, record);
    }

    private static bool MeasureButton(AutomationElement root, IntPtr window, Process process, int observationMs,
        string name, string action, Action<Sample> record)
    {
        var buttonType = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
        var condition = new AndCondition(buttonType, new PropertyCondition(AutomationElement.NameProperty, name),
            new PropertyCondition(AutomationElement.IsOffscreenProperty, false),
            new PropertyCondition(AutomationElement.IsEnabledProperty, true));
        var button = root.FindFirst(TreeScope.Descendants, condition);
        if (button == null) return false;
        object pattern;
        if (!button.TryGetCurrentPattern(InvokePattern.Pattern, out pattern))
        {
            record(new Sample { Action = action, Observation = "InvokePattern unavailable" });
            return false;
        }

        var clock = Stopwatch.StartNew();
        ((InvokePattern)pattern).Invoke();
        while (clock.ElapsedMilliseconds < observationMs && !process.HasExited)
        {
            if (IsWindowEnabled(window) && Responsive(window))
            {
                record(new Sample { Action = action, Milliseconds = clock.Elapsed.TotalMilliseconds,
                    Observation = "Invoke returned and main window responsive" });
                return true;
            }
            Thread.Sleep(5);
        }
        record(new Sample { Action = action, Observation = "Action responsiveness was not observed" });
        return false;
    }
}
