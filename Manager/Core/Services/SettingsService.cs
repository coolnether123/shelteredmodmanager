using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Manager.Core.Models;
using Manager.Core.Security;

namespace Manager.Core.Services
{
    /// <summary>
    /// Handles reading and writing application settings to INI file.
    /// Single responsibility: Settings persistence only.
    /// </summary>
    public class SettingsService
    {
        private const string INI_FILENAME = "mod_manager.ini";
        private const string LegacyNexusApiKeyKey = "NexusApiKey";
        private const string ProtectedNexusApiKeyKey = "NexusApiKeyProtected";
        private const string ProtectedNexusOAuthAccessTokenKey = "NexusOAuthAccessTokenProtected";
        private const string ProtectedNexusOAuthRefreshTokenKey = "NexusOAuthRefreshTokenProtected";
        private const string NexusOAuthExpiresAtUtcKey = "NexusOAuthExpiresAtUtc";
        private readonly string _iniPath;
        private readonly string _watchDirectory;
        internal string NexusCredentialPath { get { return Path.Combine(Path.GetDirectoryName(_iniPath), "nexus_api_key.dpapi"); } }
        private FileSystemWatcher _watcher;
        private DateTime _lastRead = DateTime.MinValue;
        private DateTime _suppressWatcherUntilUtc = DateTime.MinValue;
        private volatile bool _suppressWatcher = false;
        
        public delegate void SettingsChangedHandler(AppSettings settings);
        public event SettingsChangedHandler SettingsChanged;

        public SettingsService()
            : this(deferWatcher: false)
        {
        }

        internal SettingsService(bool deferWatcher)
        {
            string exeDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
            string smmDir = Path.Combine(exeDir, "SMM");
            string binDir;
            
            if (Directory.Exists(smmDir))
            {
                // Deployed mode: use SMM/bin folder for centralized config
                binDir = Path.Combine(smmDir, "bin");
            }
            else
            {
                // Local/Dev mode: use Manager/bin folder
                binDir = Path.Combine(exeDir, "bin");
            }

            if (!Directory.Exists(binDir)) Directory.CreateDirectory(binDir);
            _iniPath = Path.Combine(binDir, INI_FILENAME);
            _watchDirectory = binDir;
            
            if (!deferWatcher)
                SetupWatcher(binDir);
        }

        internal void StartWatching()
        {
            if (_watcher == null && !string.IsNullOrEmpty(_watchDirectory))
                SetupWatcher(_watchDirectory);
        }

        private void SetupWatcher(string directory)
        {
            try
            {
                _watcher = new FileSystemWatcher(directory, INI_FILENAME);
                _watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
                _watcher.Changed += (s, e) => OnFileChanged();
                _watcher.Created += (s, e) => OnFileChanged();
                _watcher.EnableRaisingEvents = true;
            }
            catch { }
        }

        private void OnFileChanged()
        {
            if (_suppressWatcher || DateTime.UtcNow < _suppressWatcherUntilUtc) return;
            
            // Debounce: ignore multiple events in short succession
            if ((DateTime.Now - _lastRead).TotalMilliseconds < 500) return;
            _lastRead = DateTime.Now;

            try
            {
                // Give the other process a tiny bit of time to release the file
                System.Threading.Thread.Sleep(50);
                var settings = Load();
                SettingsChanged?.Invoke(settings);
            }
            catch { }
        }

        public SettingsService(string customPath)
        {
            _iniPath = customPath;
        }

        /// <summary>
        /// Load settings from INI file
        /// </summary>
        public AppSettings Load()
        {
            var settings = new AppSettings();
            var raw = ReadIniFile();
            bool settingsSanitized = raw.Remove(LegacyNexusApiKeyKey);
            settingsSanitized = raw.Remove(ProtectedNexusApiKeyKey) || settingsSanitized;

            // Game path with auto-detection fallback
            string gamePath;
            if (raw.TryGetValue("GamePath", out gamePath))
            {
                settings.GamePath = gamePath;
            }
            
            if (string.IsNullOrEmpty(settings.GamePath))
            {
                string detected = TryAutoDetectGamePath();
                if (!string.IsNullOrEmpty(detected))
                    settings.GamePath = detected;
            }

            // Mods path derived from game path
            if (!string.IsNullOrEmpty(settings.GamePath) && File.Exists(settings.GamePath))
            {
                settings.ModsPath = Path.Combine(Path.GetDirectoryName(settings.GamePath), "mods");
            }

            // UI settings
            string darkMode;
            if (raw.TryGetValue("DarkMode", out darkMode))
            {
                bool dm;
                if (bool.TryParse(darkMode, out dm))
                    settings.DarkMode = dm;
            }

            // Developer settings
            string devMode;
            if (raw.TryGetValue("DevMode", out devMode))
            {
                bool dv;
                if (bool.TryParse(devMode, out dv))
                    settings.DevMode = dv;
            }

            string logLevel;
            if (raw.TryGetValue("LogLevel", out logLevel))
                settings.LogLevel = logLevel;

            string debugLogScope;
            if (raw.TryGetValue("DebugLogScope", out debugLogScope))
                settings.DebugLogScope = debugLogScope;

            string logCategories;
            if (raw.TryGetValue("LogCategories", out logCategories))
            {
                var categories = logCategories.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                settings.LogCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var cat in categories)
                {
                    settings.LogCategories.Add(cat.Trim());
                }
            }

            string ignoreOrder;
            if (raw.TryGetValue("IgnoreOrderChecks", out ignoreOrder))
            {
                bool io;
                if (bool.TryParse(ignoreOrder, out io))
                    settings.IgnoreOrderChecks = io;
            }

            string skipHarmony;
            if (raw.TryGetValue("SkipHarmonyDependencyCheck", out skipHarmony))
            {
                bool sh;
                if (bool.TryParse(skipHarmony, out sh))
                    settings.SkipHarmonyDependencyCheck = sh;
            }

            string includeNexusPrerelease;
            if (raw.TryGetValue("IncludeNexusPrereleaseFiles", out includeNexusPrerelease))
            {
                bool include;
                if (bool.TryParse(includeNexusPrerelease, out include))
                    settings.IncludeNexusPrereleaseFiles = include;
            }

            string bitness;
            if (raw.TryGetValue("GameBitness", out bitness))
                settings.GameBitness = bitness;
            
            string autoCondense;
            if (raw.TryGetValue("AutoCondenseSaves", out autoCondense))
                settings.AutoCondenseSaves = NormalizeAutoCondensePreference(autoCondense);

            string saveBackupRetention;
            if (raw.TryGetValue("SaveBackupRetention", out saveBackupRetention))
                settings.SaveBackupRetention = AppSettings.ParseSaveBackupRetention(saveBackupRetention, settings.SaveBackupRetention);

            string performanceSetting;
            bool performanceValue;
            if (raw.TryGetValue("EnableVanillaPerfFixes", out performanceSetting) && TryParseManagerBool(performanceSetting, out performanceValue))
                settings.EnableVanillaPerfFixes = performanceValue;
            if (raw.TryGetValue("SkipIntroLogos", out performanceSetting) && TryParseManagerBool(performanceSetting, out performanceValue))
                settings.SkipIntroLogos = performanceValue;
            if (raw.TryGetValue("FastLoadingTransitions", out performanceSetting) && TryParseManagerBool(performanceSetting, out performanceValue))
                settings.FastLoadingTransitions = performanceValue;

            string apiVersion;
            if (raw.TryGetValue("InstalledModApiVersion", out apiVersion))
                settings.InstalledModApiVersion = apiVersion;

            string shelteredApiVersion;
            if (raw.TryGetValue("InstalledShelteredApiVersion", out shelteredApiVersion))
                settings.InstalledShelteredApiVersion = shelteredApiVersion;

            string enableNexus;
            if (raw.TryGetValue("EnableNexusIntegration", out enableNexus))
            {
                bool enabled;
                if (bool.TryParse(enableNexus, out enabled))
                    settings.EnableNexusIntegration = enabled;
            }

            // Public 2.0 builds do not expose Nexus API upload/publish.
            // Keep the setting key self-healing for older configs that enabled the experimental tab.
            settings.EnableExperimentalPublishTab = false;

            string lastSeenReleaseNoticeVersion;
            if (raw.TryGetValue("LastSeenReleaseNoticeVersion", out lastSeenReleaseNoticeVersion))
                settings.LastSeenReleaseNoticeVersion = lastSeenReleaseNoticeVersion;

            string nexusDomain;
            if (raw.TryGetValue("NexusGameDomain", out nexusDomain))
                settings.NexusGameDomain = nexusDomain;

            string protectedAccessToken;
            if (raw.TryGetValue(ProtectedNexusOAuthAccessTokenKey, out protectedAccessToken) &&
                !string.IsNullOrEmpty(protectedAccessToken))
            {
                string accessToken;
                if (NexusOAuthTokenProtector.TryUnprotectAccessToken(protectedAccessToken, out accessToken))
                    settings.NexusOAuthTokens.AccessToken = accessToken;
                else
                {
                    raw.Remove(ProtectedNexusOAuthAccessTokenKey);
                    settingsSanitized = true;
                    System.Diagnostics.Debug.WriteLine("Invalid Nexus OAuth access-token state was removed.");
                }
            }

            string protectedRefreshToken;
            if (raw.TryGetValue(ProtectedNexusOAuthRefreshTokenKey, out protectedRefreshToken) &&
                !string.IsNullOrEmpty(protectedRefreshToken))
            {
                string refreshToken;
                if (NexusOAuthTokenProtector.TryUnprotectRefreshToken(protectedRefreshToken, out refreshToken))
                    settings.NexusOAuthTokens.RefreshToken = refreshToken;
                else
                {
                    raw.Remove(ProtectedNexusOAuthRefreshTokenKey);
                    settingsSanitized = true;
                    System.Diagnostics.Debug.WriteLine("Invalid Nexus OAuth refresh-token state was removed.");
                }
            }

            string oauthExpiresAt;
            DateTime parsedExpiresAt;
            if (raw.TryGetValue(NexusOAuthExpiresAtUtcKey, out oauthExpiresAt) &&
                DateTime.TryParse(
                    oauthExpiresAt,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal |
                        System.Globalization.DateTimeStyles.AssumeUniversal,
                    out parsedExpiresAt))
            {
                settings.NexusOAuthTokens.ExpiresAtUtc = parsedExpiresAt.ToUniversalTime();
            }

            string managerNexusModId;
            if (raw.TryGetValue("ManagerNexusModId", out managerNexusModId))
            {
                int parsedManagerModId;
                if (int.TryParse(managerNexusModId, out parsedManagerModId))
                    settings.ManagerNexusModId = parsedManagerModId;
            }

            if (settings.ManagerNexusModId <= 0 &&
                string.Equals(settings.NexusGameDomain ?? "sheltered", "sheltered", StringComparison.OrdinalIgnoreCase))
            {
                settings.ManagerNexusModId = 1;
            }

            if (!settings.NexusOAuthTokens.HasAccessToken && !settings.NexusOAuthTokens.HasRefreshToken)
                settingsSanitized = raw.Remove(NexusOAuthExpiresAtUtcKey) || settingsSanitized;

            string autoLoadSlot;
            if (raw.TryGetValue("AutoLoadSaveSlot", out autoLoadSlot))
            {
                if (int.TryParse(autoLoadSlot, out int slot))
                    settings.AutoLoadSaveSlot = slot;
            }

            string autoLoadIdentity;
            if (raw.TryGetValue("AutoLoadSaveIdentity", out autoLoadIdentity))
                settings.AutoLoadSaveIdentity = autoLoadIdentity;

            string windowX;
            if (raw.TryGetValue("WindowX", out windowX))
            {
                if (int.TryParse(windowX, out int x))
                    settings.WindowX = x;
            }

            string windowY;
            if (raw.TryGetValue("WindowY", out windowY))
            {
                if (int.TryParse(windowY, out int y))
                    settings.WindowY = y;
            }

            string windowWidth;
            if (raw.TryGetValue("WindowWidth", out windowWidth))
            {
                if (int.TryParse(windowWidth, out int width))
                    settings.WindowWidth = width;
            }

            string windowHeight;
            if (raw.TryGetValue("WindowHeight", out windowHeight))
            {
                if (int.TryParse(windowHeight, out int height))
                    settings.WindowHeight = height;
            }

            string windowMaximized;
            if (raw.TryGetValue("WindowMaximized", out windowMaximized))
            {
                if (bool.TryParse(windowMaximized, out bool maximized))
                    settings.WindowMaximized = maximized;
            }

            settings.LastSessionUtc = ReadUtc(raw, "LastSessionUtc");
            settings.LastCrashCheckUtc = ReadUtc(raw, "LastCrashCheckUtc");

            if (settingsSanitized)
                WriteIniFile(raw);

            return settings;
        }

        /// <summary>
        /// Reads only the save-condense preference currently persisted on disk.
        /// The game can update this value while the manager is still running.
        /// </summary>
        public string LoadAutoCondensePreference()
        {
            string value;
            return ReadIniFile().TryGetValue("AutoCondenseSaves", out value)
                ? NormalizeAutoCondensePreference(value)
                : "ask";
        }

        private static string NormalizeAutoCondensePreference(string value)
        {
            string normalized = (value ?? string.Empty).Trim().ToLowerInvariant();
            if (normalized == "yes" || normalized == "true") return "yes";
            if (normalized == "no" || normalized == "false") return "no";
            return "ask";
        }

        /// <summary>
        /// Save settings to INI file
        /// </summary>
        public void Save(AppSettings settings)
        {
            if (settings == null) return;

            // Read existing keys first to preserve unknown ones
            var data = ReadIniFile();
            
            data["GamePath"] = settings.GamePath ?? string.Empty;
            data["DarkMode"] = settings.DarkMode.ToString();
            data["DevMode"] = settings.DevMode.ToString();
            data["LogLevel"] = settings.LogLevel ?? "Info";
            data["DebugLogScope"] = settings.DebugLogScope ?? AppSettings.DebugLogScopeMod;
            
            // Convert HashSet to comma-separated string
            var cats = settings.LogCategories ?? new HashSet<string>();
            data["LogCategories"] = string.Join(",", new List<string>(cats).ToArray());
            
            data["IgnoreOrderChecks"] = settings.IgnoreOrderChecks.ToString();
            data["SkipHarmonyDependencyCheck"] = settings.SkipHarmonyDependencyCheck.ToString();
            data["IncludeNexusPrereleaseFiles"] = settings.IncludeNexusPrereleaseFiles.ToString();
            data["GameBitness"] = settings.GameBitness ?? string.Empty;
            data["AutoCondenseSaves"] = NormalizeAutoCondensePreference(settings.AutoCondenseSaves);
            data["SaveBackupRetention"] = AppSettings.FormatSaveBackupRetention(settings.SaveBackupRetention);
            WritePerformanceSettings(data, settings);
            data["InstalledModApiVersion"] = settings.InstalledModApiVersion ?? string.Empty;
            data["InstalledShelteredApiVersion"] = settings.InstalledShelteredApiVersion ?? string.Empty;
            data["EnableNexusIntegration"] = settings.EnableNexusIntegration.ToString();
            data["EnableExperimentalPublishTab"] = false.ToString();
            data["LastSeenReleaseNoticeVersion"] = settings.LastSeenReleaseNoticeVersion ?? string.Empty;
            data["NexusGameDomain"] = settings.NexusGameDomain ?? "sheltered";
            data.Remove(LegacyNexusApiKeyKey);
            data.Remove(ProtectedNexusApiKeyKey);
            NexusOAuthTokenSet oauthTokens = settings.NexusOAuthTokens;
            PersistProtectedSecret(
                data,
                ProtectedNexusOAuthAccessTokenKey,
                oauthTokens.AccessToken,
                NexusOAuthTokenProtector.ProtectAccessToken);
            PersistProtectedSecret(
                data,
                ProtectedNexusOAuthRefreshTokenKey,
                oauthTokens.RefreshToken,
                NexusOAuthTokenProtector.ProtectRefreshToken);
            data[NexusOAuthExpiresAtUtcKey] = oauthTokens.ExpiresAtUtc > DateTime.MinValue
                ? oauthTokens.ExpiresAtUtc.ToUniversalTime().ToString("o", System.Globalization.CultureInfo.InvariantCulture)
                : string.Empty;
            data["ManagerNexusModId"] = settings.ManagerNexusModId.ToString();
            data["AutoLoadSaveSlot"] = settings.AutoLoadSaveSlot.ToString();
            data["AutoLoadSaveIdentity"] = settings.AutoLoadSaveIdentity ?? string.Empty;
            data["WindowX"] = settings.WindowX.ToString();
            data["WindowY"] = settings.WindowY.ToString();
            data["WindowWidth"] = settings.WindowWidth.ToString();
            data["WindowHeight"] = settings.WindowHeight.ToString();
            data["WindowMaximized"] = settings.WindowMaximized.ToString();
            data["LastSessionUtc"] = FormatUtc(settings.LastSessionUtc);
            data["LastCrashCheckUtc"] = FormatUtc(settings.LastCrashCheckUtc);

            WriteIniFile(data);
            
            if (SettingsChanged != null)
                SettingsChanged(settings);
        }

        internal void WriteGameLaunchSettings(string iniPath, AppSettings settings)
        {
            var data = new Dictionary<string, string>
            {
                { "GamePath", settings.GamePath ?? string.Empty },
                { "DarkMode", settings.DarkMode.ToString() },
                { "DevMode", settings.DevMode.ToString() },
                { "LogLevel", settings.LogLevel ?? "Info" },
                { "DebugLogScope", settings.DebugLogScope ?? AppSettings.DebugLogScopeMod },
                { "AutoCondenseSaves", settings.AutoCondenseSaves ?? "ask" },
                { "SaveBackupRetention", AppSettings.FormatSaveBackupRetention(settings.SaveBackupRetention) },
                { "IgnoreOrderChecks", settings.IgnoreOrderChecks.ToString() },
                { "AutoLoadSaveSlot", settings.AutoLoadSaveSlot.ToString() },
                { "AutoLoadSaveIdentity", settings.AutoLoadSaveIdentity ?? string.Empty }
            };
            WritePerformanceSettings(data, settings);

            WriteLaunchSettings(iniPath, data);
        }

        internal static bool TryParseManagerBool(string raw, out bool value)
        {
            value = false;
            if (string.IsNullOrEmpty(raw))
                return false;

            string trimmed = raw.Trim();
            if (trimmed.Length == 0)
                return false;

            if (bool.TryParse(trimmed, out value))
                return true;

            string lower = trimmed.ToLowerInvariant();
            if (lower == "1" || lower == "yes" || lower == "y" || lower == "on" || lower == "true")
            {
                value = true;
                return true;
            }

            if (lower == "0" || lower == "no" || lower == "n" || lower == "off" || lower == "false")
            {
                value = false;
                return true;
            }

            return false;
        }

        private static void WritePerformanceSettings(Dictionary<string, string> data, AppSettings settings)
        {
            data["EnableVanillaPerfFixes"] = settings.EnableVanillaPerfFixes.ToString();
            data["SkipIntroLogos"] = settings.SkipIntroLogos.ToString();
            data["FastLoadingTransitions"] = settings.FastLoadingTransitions.ToString();
        }

        private static DateTime ReadUtc(Dictionary<string, string> raw, string key)
        {
            string value;
            DateTime parsed;
            if (raw.TryGetValue(key, out value) &&
                DateTime.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out parsed))
                return parsed.ToUniversalTime();
            return DateTime.MinValue;
        }

        private static string FormatUtc(DateTime value)
        {
            return value == DateTime.MinValue ? string.Empty : value.ToUniversalTime().ToString("o", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static void PersistProtectedSecret(
            Dictionary<string, string> data,
            string key,
            string plainText,
            Func<string, string> protect)
        {
            if (string.IsNullOrEmpty(plainText))
            {
                data[key] = string.Empty;
                return;
            }

            string protectedValue = protect(plainText);
            if (!string.IsNullOrEmpty(protectedValue))
            {
                data[key] = protectedValue;
                return;
            }

            if (!data.ContainsKey(key))
                data[key] = string.Empty;
            System.Diagnostics.Debug.WriteLine("Failed to protect " + key + ". Keeping the previously stored protected value.");
        }

        internal void WriteLaunchSettings(string launchIniPath, Dictionary<string, string> launchSettings)
        {
            if (!string.Equals(Path.GetFullPath(launchIniPath), Path.GetFullPath(_iniPath), StringComparison.OrdinalIgnoreCase))
            {
                var lines = new[] { "# Generated by Manager at launch" };
                File.WriteAllLines(launchIniPath, lines.Concat(launchSettings.Select(pair => pair.Key + "=" + pair.Value)).ToArray());
                return;
            }

            var data = ReadIniFile();
            foreach (var setting in launchSettings)
                data[setting.Key] = setting.Value;
            WriteIniFile(data);
        }

        private Dictionary<string, string> ReadIniFile(string path = null)
        {
            var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            path = path ?? _iniPath;
            if (!File.Exists(path))
                return settings;

            try
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    if (string.IsNullOrEmpty(line) || line.Trim().Length == 0 || line.TrimStart().StartsWith("#"))
                        continue;

                    var parts = line.Split(new char[] { '=' }, 2);
                    if (parts.Length == 2)
                    {
                        settings[parts[0].Trim()] = parts[1].Trim();
                    }
                }
            }
            catch (Exception ex)
            {
                throw new IOException("Settings could not be read. The saved settings were preserved.", ex);
            }

            return settings;
        }

        private void WriteIniFile(Dictionary<string, string> data)
        {
            try
            {
                _suppressWatcher = true;
                
                var lines = new List<string>();
                lines.Add("# Sheltered Mod Manager Configuration");
                lines.Add("# Last modified: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                lines.Add("");

                var sortedKeys = new List<string>(data.Keys);
                sortedKeys.Sort();
                
                foreach (var key in sortedKeys)
                {
                    lines.Add(key + "=" + data[key]);
                }

                AtomicFile.WriteAllText(_iniPath, string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine);
                
                // Ignore the watcher echo from our own write without blocking the UI thread.
                _suppressWatcherUntilUtc = DateTime.UtcNow.AddMilliseconds(250);
            }
            catch (Exception ex)
            {
                throw new IOException("Settings could not be saved.", ex);
            }
            finally
            {
                _suppressWatcher = false;
            }
        }

        private string TryAutoDetectGamePath()
        {
            try
            {
                string[] exeNames = new string[] { "Sheltered.exe", "ShelteredWindows64_EOS.exe" };

                // 1. Check current directory and parents first (avoids process enumeration in normal installs)
                string exeDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                var localDirs = new List<string>();
                localDirs.Add(exeDir);
                var parent = Directory.GetParent(exeDir);
                if (parent != null) localDirs.Add(parent.FullName);
                DirectoryInfo grandparent = parent != null ? parent.Parent : null;
                if (grandparent != null) localDirs.Add(grandparent.FullName);

                foreach (var dir in localDirs)
                {
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                    foreach (var exeName in exeNames)
                    {
                        string path = Path.Combine(dir, exeName);
                        if (File.Exists(path))
                            return path;
                    }
                }

                // 2. Check if game is already running
                try
                {
                    foreach (var exeName in exeNames)
                    {
                        var procs = System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exeName));
                        if (procs.Length > 0)
                        {
                            string path = procs[0].MainModule.FileName;
                            if (File.Exists(path)) return path;
                        }
                    }
                }
                catch { }

                // 3. Check common Steam/GOG locations
                var searchDirs = new List<string>();
                try
                {
                    using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 356040"))
                    {
                        var installPath = key?.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(installPath)) searchDirs.Add(installPath);
                    }
                }
                catch { }

                try
                {
                    using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                    {
                        var steamPath = key?.GetValue("SteamPath") as string;
                        if (!string.IsNullOrEmpty(steamPath))
                        {
                            searchDirs.Add(Path.Combine(steamPath, @"steamapps\common\Sheltered"));
                        }
                    }
                }
                catch { }

                // Common C: paths
                searchDirs.Add(@"C:\Program Files (x86)\Steam\steamapps\common\Sheltered");
                searchDirs.Add(@"C:\Program Files\Steam\steamapps\common\Sheltered");
                searchDirs.Add(@"C:\Program Files (x86)\GOG Galaxy\Games\Sheltered");
                searchDirs.Add(@"C:\Program Files\GOG Galaxy\Games\Sheltered");
                searchDirs.Add(@"C:\GOG Games\Sheltered");

                foreach (var dir in searchDirs)
                {
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;

                    foreach (var exeName in exeNames)
                    {
                        string path = Path.Combine(dir, exeName);
                        if (File.Exists(path))
                            return path;
                    }
                }
            }
            catch { }

            return string.Empty;
        }
    }
}
