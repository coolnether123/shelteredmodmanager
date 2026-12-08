using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

public sealed class GameTimingDesktop
{
    private readonly Thread invocation;
    private Exception failure;
    public DateTime ClickUtc { get; private set; }
    public long ClickTimestamp { get; private set; }
    public long ReturnedTimestamp { get; private set; }
    public bool Completed { get { return invocation.Join(0); } }
    public string Failure { get { return failure == null ? null : failure.Message; } }

    public GameTimingDesktop(IntPtr window, string tabName, string actionName, long latestClickTimestamp)
    {
        invocation = new Thread(delegate()
        {
            try
            {
                var root = AutomationElement.FromHandle(window);
                if (!string.IsNullOrEmpty(tabName))
                {
                    var tab = Find(root, ControlType.TabItem, tabName);
                    var selection = (SelectionItemPattern)tab.GetCurrentPattern(SelectionItemPattern.Pattern);
                    if (!selection.Current.IsSelected) selection.Select();
                }
                var button = Find(root, ControlType.Button, actionName);
                if (button.Current.IsOffscreen || !button.Current.IsEnabled)
                    throw new InvalidOperationException("The launch button is not visible and enabled.");
                var invoke = (InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern);
                long timestamp = Stopwatch.GetTimestamp();
                if (timestamp > latestClickTimestamp)
                    throw new TimeoutException("The launch admission window expired during UI Automation lookup.");
                ClickUtc = DateTime.UtcNow;
                ClickTimestamp = timestamp;
                invoke.Invoke();
                ReturnedTimestamp = Stopwatch.GetTimestamp();
            }
            catch (Exception error) { failure = error; }
        });
        invocation.IsBackground = true;
        invocation.SetApartmentState(ApartmentState.MTA);
        invocation.Start();
    }

    private static AutomationElement Find(AutomationElement root, ControlType type, string name)
    {
        var element = root.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, type),
            new PropertyCondition(AutomationElement.NameProperty, name)));
        if (element == null) throw new InvalidOperationException("UI Automation could not find " + name + ".");
        return element;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect bounds);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref Point origin);
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

    public static bool SaveGameFrame(uint pid, string path)
    {
        SetProcessDPIAware();
        IntPtr foreground = GetForegroundWindow();
        uint owner;
        Point origin = new Point();
        Rect bounds;
        if (foreground == IntPtr.Zero || GetWindowThreadProcessId(foreground, out owner) == 0 || owner != pid ||
            !GetClientRect(foreground, out bounds) || !ClientToScreen(foreground, ref origin))
            return false;
        int width = bounds.Right - bounds.Left;
        int height = bounds.Bottom - bounds.Top;
        if (width <= 0 || height <= 0) return false;
        using (var image = new Bitmap(width, height))
        {
            using (var graphics = Graphics.FromImage(image))
                graphics.CopyFromScreen(origin.X, origin.Y, 0, 0, image.Size);
            if (GetForegroundWindow() != foreground) return false;
            image.Save(path, ImageFormat.Png);
        }
        return true;
    }
}
