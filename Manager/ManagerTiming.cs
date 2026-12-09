using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Manager
{
    /// <summary>Opt-in phase and UI timings for a private local diagnostics file.</summary>
    internal static class ManagerTiming
    {
        private static Trace _trace;

        internal static bool Enabled { get { return _trace != null; } }

        internal static void Start()
        {
            string path = Environment.GetEnvironmentVariable("SMM_MANAGER_TIMING_FILE");
            if (string.IsNullOrEmpty(path))
                return;

            long main = Stopwatch.GetTimestamp();
            DateTime enteredUtc = DateTime.UtcNow;
            try
            {
                _trace = new Trace(Path.GetFullPath(path), main, enteredUtc);
                Application.Idle += OnIdle;
            }
            catch
            {
                _trace = null;
            }
        }

        internal static Span Phase(string name)
        {
            return _trace == null ? null : new Span(_trace, name, false);
        }

        internal static Span Action(string name)
        {
            return _trace == null ? null : new Span(_trace, name, true);
        }

        internal static void FormConstructed()
        {
            if (_trace != null)
                _trace.Record("startup", "Main to form constructed", _trace.Main, 0);
        }

        internal static void FirstPaint()
        {
            if (_trace == null || _trace.Painted)
                return;
            _trace.Painted = true;
            _trace.Record("startup", "first paint", _trace.Main, 0);
        }

        internal static void Prepared()
        {
            if (_trace != null)
                _trace.Prepared = true;
        }

        private static void OnIdle(object sender, EventArgs e)
        {
            Trace trace = _trace;
            if (trace.Painted && trace.Prepared && !trace.Ready)
            {
                trace.Ready = true;
                trace.Record("startup", "ready", trace.Main, 0);
            }

            foreach (Span action in trace.PendingRenders)
                trace.Record("render", action.Name, action.Start, action.Cpu);
            trace.PendingRenders.Clear();
        }

        internal sealed class Span : IDisposable
        {
            private readonly Trace _owner;
            private readonly bool _render;
            internal readonly string Name;
            internal readonly long Start;
            internal readonly double Cpu;

            internal Span(Trace owner, string name, bool render)
            {
                Start = Stopwatch.GetTimestamp();
                Cpu = owner.CpuMilliseconds;
                _owner = owner;
                Name = name;
                _render = render;
                if (!render)
                    owner.Record("begin", name, Start, Cpu);
            }

            internal void Milestone(string name)
            {
                _owner.Record("milestone", name, Start, Cpu);
            }

            public void Dispose()
            {
                _owner.Record(_render ? "handler" : "phase", Name, Start, Cpu);
                if (_render)
                    _owner.PendingRenders.Add(this);
            }
        }

        internal sealed class Trace
        {
            private readonly string _path;
            private readonly Process _process;
            private readonly StringBuilder _pending = new StringBuilder();
            private bool _writing;
            internal readonly long Main;
            internal readonly List<Span> PendingRenders = new List<Span>();
            internal bool Painted;
            internal bool Prepared;
            internal bool Ready;

            internal Trace(string path, long main, DateTime enteredUtc)
            {
                _path = path;
                Main = main;
                _process = Process.GetCurrentProcess();
                double beforeMain = (enteredUtc - _process.StartTime.ToUniversalTime()).TotalMilliseconds;
                Enqueue("startup\tprocess to Main\t0\t" +
                    beforeMain.ToString("F3", CultureInfo.InvariantCulture) + "\t" +
                    CpuMilliseconds.ToString("F3", CultureInfo.InvariantCulture));
            }

            internal double CpuMilliseconds
            {
                get
                {
                    try { return _process.TotalProcessorTime.TotalMilliseconds; }
                    catch (InvalidOperationException) { return double.NaN; }
                    catch (Win32Exception) { return double.NaN; }
                }
            }

            internal void Record(string kind, string name, long started, double cpuStart)
            {
                long now = Stopwatch.GetTimestamp();
                Enqueue(string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2:F3}\t{3:F3}\t{4:F3}",
                    kind, name, Milliseconds(now - Main), Milliseconds(now - started), CpuMilliseconds - cpuStart));
            }

            private static double Milliseconds(long ticks)
            {
                return ticks * 1000.0 / Stopwatch.Frequency;
            }

            private void Enqueue(string line)
            {
                lock (_pending)
                {
                    _pending.AppendLine(line);
                    if (_writing)
                        return;
                    _writing = true;
                    ThreadPool.QueueUserWorkItem(Write);
                }
            }

            private void Write(object state)
            {
                for (;;)
                {
                    string contents;
                    lock (_pending)
                    {
                        if (_pending.Length == 0)
                        {
                            _writing = false;
                            return;
                        }
                        contents = _pending.ToString();
                        _pending.Length = 0;
                    }

                    try { File.AppendAllText(_path, contents); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (System.Security.SecurityException) { }
                    catch (ArgumentException) { }
                    catch (NotSupportedException) { }
                }
            }
        }
    }
}
