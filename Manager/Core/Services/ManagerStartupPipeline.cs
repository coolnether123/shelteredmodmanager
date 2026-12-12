using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Manager.Core.Models;
using Smm.FirstRun;

namespace Manager.Core.Services
{
    /// <summary>
    /// Consolidates Manager startup into named phases, runs read-only startup I/O
    /// on a dedicated background thread (avoiding ThreadPool starvation under load)
    /// while WinForms constructs the shell, and emits a compact phase summary into
    /// the Activity Log when Developer mode is enabled.
    /// </summary>
    internal sealed class ManagerStartupPipeline
    {
        internal sealed class PhaseRecord
        {
            public string Name;
            public double ElapsedMs;
            public bool Background;
        }

        internal sealed class PrefetchResult
        {
            public string GamePath;
            public string ModsPath;
            public DateTime NewSinceUtc;
            public bool SkipHarmonyDependencyCheck;

            public Dictionary<string, string> InstalledApiVersions;
            public ModDiscoveryService DiscoveryService;
            public List<ModItem> AllMods;
            public List<ModItem> EnabledMods;
            public List<ModItem> DisabledMods;
            public LoadOrderValidation Validation;
            public HashSet<string> NewModIds;
            public string LoadOrderError;
            public List<SaveSlotInfo> Saves;

            public bool FirstRunFastPathVerified;
            public bool HasFirstRunBackup;
            public bool HasImportedLegacyWrappers;
            public bool IsLegacyRoot;
            public bool FirstRunActionCheckDone;
            public double PrefetchWallMs;
        }

        private readonly object _recordsSync = new object();
        private readonly List<PhaseRecord> _records = new List<PhaseRecord>();
        private readonly long _pipelineStartTicks;
        private readonly ManualResetEvent _prefetchDone = new ManualResetEvent(false);
        private PrefetchResult _prefetchResult;
        private bool _prefetchStarted;

        internal ManagerStartupPipeline()
        {
            _pipelineStartTicks = Stopwatch.GetTimestamp();
        }

        internal sealed class PhaseScope : IDisposable
        {
            private readonly ManagerStartupPipeline _pipeline;
            private readonly string _name;
            private readonly bool _background;
            private readonly long _startTicks;
            private readonly ManagerTiming.Span _timingSpan;

            internal PhaseScope(ManagerStartupPipeline pipeline, string name, bool background, bool recordManagerTiming)
            {
                _pipeline = pipeline;
                _name = name;
                _background = background;
                _startTicks = Stopwatch.GetTimestamp();
                _timingSpan = recordManagerTiming ? ManagerTiming.Phase(name) : null;
            }

            public void Dispose()
            {
                if (_timingSpan != null)
                    _timingSpan.Dispose();
                double elapsedMs = (Stopwatch.GetTimestamp() - _startTicks) * 1000.0 / Stopwatch.Frequency;
                _pipeline.RecordPhase(_name, elapsedMs, _background);
            }
        }

        internal PhaseScope BeginPhase(string name, bool background = false, bool recordManagerTiming = true)
        {
            return new PhaseScope(this, name, background, recordManagerTiming);
        }

        internal void RecordPhase(string name, double elapsedMs, bool background = false)
        {
            lock (_recordsSync)
            {
                _records.Add(new PhaseRecord
                {
                    Name = name,
                    ElapsedMs = elapsedMs,
                    Background = background
                });
            }
        }

        internal void StartPrefetch(AppSettings settings, LoadOrderService orderService, Func<bool> isGameRunning)
        {
            if (_prefetchStarted)
                return;
            _prefetchStarted = true;

            if (settings == null || !settings.IsGamePathValid)
            {
                _prefetchDone.Set();
                return;
            }

            string gamePath = settings.GamePath;
            string modsPath = settings.ModsPath;
            bool skipHarmony = settings.SkipHarmonyDependencyCheck;
            DateTime newSinceUtc = settings.LastSessionUtc == DateTime.MinValue ? DateTime.MaxValue : settings.LastSessionUtc;

            // Dedicated background thread so heavy host/ThreadPool load cannot delay startup I/O.
            var worker = new Thread(delegate()
            {
                long start = Stopwatch.GetTimestamp();
                var result = new PrefetchResult
                {
                    GamePath = gamePath,
                    ModsPath = modsPath,
                    NewSinceUtc = newSinceUtc,
                    SkipHarmonyDependencyCheck = skipHarmony
                };

                try
                {
                    string gameDir = Path.GetDirectoryName(gamePath);
                    string smmPath = Path.Combine(gameDir, "SMM");
                    string modApiPath = Path.Combine(smmPath, "ModAPI.dll");

                    using (BeginPhase("prefetch API versions", background: true, recordManagerTiming: false))
                    {
                        try { result.InstalledApiVersions = AssemblyVersionChecker.GetInstalledApiVersions(smmPath); }
                        catch { result.InstalledApiVersions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }
                    }

                    result.DiscoveryService = new ModDiscoveryService(result.InstalledApiVersions, modApiPath);

                    using (BeginPhase("prefetch mods and load order", background: true, recordManagerTiming: false))
                    {
                        if (!string.IsNullOrEmpty(modsPath) && Directory.Exists(modsPath))
                        {
                            try
                            {
                                result.AllMods = result.DiscoveryService.DiscoverMods(modsPath);
                                string[] order = orderService.ReadOrder(modsPath);
                                if (result.AllMods.Count == 0)
                                {
                                    result.EnabledMods = new List<ModItem>();
                                    result.DisabledMods = new List<ModItem>();
                                    result.Validation = new LoadOrderValidation();
                                }
                                else
                                {
                                    result.EnabledMods = orderService.GetEnabledMods(result.AllMods, order);
                                    result.DisabledMods = orderService.GetDisabledMods(result.AllMods, order);
                                    result.Validation = result.EnabledMods.Count == 0
                                        ? new LoadOrderValidation()
                                        : orderService.ValidateOrder(result.EnabledMods, order, skipHarmony);
                                }

                                result.NewModIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                if (newSinceUtc != DateTime.MaxValue)
                                {
                                    foreach (ModItem mod in result.AllMods)
                                    {
                                        try
                                        {
                                            if (!string.IsNullOrEmpty(mod.RootPath) && Directory.GetCreationTimeUtc(mod.RootPath) > newSinceUtc)
                                                result.NewModIds.Add(mod.Id);
                                        }
                                        catch (IOException) { }
                                        catch (UnauthorizedAccessException) { }
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                result.LoadOrderError = ex.Message;
                            }
                        }
                    }

                    using (BeginPhase("prefetch saves", background: true, recordManagerTiming: false))
                    {
                        try { result.Saves = new SaveDiscoveryService().DiscoverSaves(gamePath); }
                        catch { result.Saves = new List<SaveSlotInfo>(); }
                    }

                    using (BeginPhase("prefetch first-run state", background: true, recordManagerTiming: false))
                    {
                        TryFastPathFirstRun(result, gameDir, gamePath, modsPath, isGameRunning);
                    }
                }
                catch
                {
                    // Any unexpected failure falls back cleanly to the UI-thread path.
                }
                finally
                {
                    result.PrefetchWallMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                    _prefetchResult = result;
                    _prefetchDone.Set();
                }
            });
            worker.IsBackground = true;
            worker.Name = "SMM-StartupPrefetch";
            worker.Start();
        }

        private static void TryFastPathFirstRun(
            PrefetchResult result,
            string gameDir,
            string gamePath,
            string modsPath,
            Func<bool> isGameRunning)
        {
            try
            {
                bool hasPendingStaging = !string.IsNullOrEmpty(modsPath)
                    && Directory.Exists(Path.Combine(modsPath, "_smm_staging"));

                var backup = new PreUpgradeSaveBackup(gameDir);
                bool hasBackup = backup.HasBackup;
                var migration = new LegacyInstallMigration(gamePath);
                var wrappers = migration.FindWrappers().ToArray();
                bool hasUnimportedWrapper = false;
                bool hasImportedWrapper = false;
                for (int i = 0; i < wrappers.Length; i++)
                {
                    if (migration.WasImported(wrappers[i]))
                        hasImportedWrapper = true;
                    else
                        hasUnimportedWrapper = true;
                }

                result.HasFirstRunBackup = hasBackup;
                result.HasImportedLegacyWrappers = hasImportedWrapper;
                result.FirstRunActionCheckDone = true;

                // Only complete first-run preparation in the background when no interactive
                // dialog, staging recovery, or new backup capture is required. When a valid
                // pre-2.0 backup already exists and nothing needs import/recovery, Ensure()
                // only verifies the backup marker and writes no game/save files, so we do
                // not need an expensive full process-table snapshot at startup.
                if (hasPendingStaging || !hasBackup || hasUnimportedWrapper)
                    return;

                // Verify the existing backup marker under its lock, identical to PrepareFirstRun.
                backup.Ensure();
                string modApiVersion;
                bool isModernModApi = result.InstalledApiVersions != null
                    && result.InstalledApiVersions.TryGetValue("ModAPI", out modApiVersion)
                    && !string.IsNullOrEmpty(modApiVersion)
                    && modApiVersion.StartsWith("2.", StringComparison.Ordinal);
                result.IsLegacyRoot = !isModernModApi && migration.IsLegacyRoot;
                result.FirstRunFastPathVerified = true;
            }
            catch
            {
                result.FirstRunFastPathVerified = false;
            }
        }

        internal PrefetchResult WaitForPrefetch(AppSettings currentSettings)
        {
            if (!_prefetchStarted)
                return null;

            _prefetchDone.WaitOne();
            PrefetchResult result = _prefetchResult;
            if (result == null || currentSettings == null)
                return null;

            if (!string.Equals(result.GamePath, currentSettings.GamePath, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(result.ModsPath, currentSettings.ModsPath, StringComparison.OrdinalIgnoreCase))
            {
                // Settings changed (for example, injected by a test harness); caller falls back to sync.
                return null;
            }

            return result;
        }

        internal string FormatDeveloperSummary()
        {
            double totalMs = (Stopwatch.GetTimestamp() - _pipelineStartTicks) * 1000.0 / Stopwatch.Frequency;
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "Startup pipeline ({0:F1} ms): ", totalMs);
            lock (_recordsSync)
            {
                for (int i = 0; i < _records.Count; i++)
                {
                    if (i > 0)
                        sb.Append(", ");
                    PhaseRecord r = _records[i];
                    sb.AppendFormat(CultureInfo.InvariantCulture, "{0}{1}={2:F1}ms",
                        r.Background ? "[bg] " : string.Empty, r.Name, r.ElapsedMs);
                }
            }
            return sb.ToString();
        }
    }
}
