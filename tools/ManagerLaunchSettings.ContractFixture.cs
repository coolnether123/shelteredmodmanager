using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Manager.Core.Models;
using Manager.Core.Security;
using Manager.Core.Services;

internal static partial class ManagerLaunchSettingsFixture
{
    private static int Main()
    {
        string smm = Path.GetDirectoryName(typeof(ManagerLaunchSettingsFixture).Assembly.Location);
        string game = Path.GetDirectoryName(smm);
        string gameExe = Path.Combine(game, "Sheltered.exe");
        string bin = Path.Combine(smm, "bin");
        Directory.CreateDirectory(bin);
        string ini = Path.Combine(bin, "mod_manager.ini");
        string access = NexusOAuthTokenProtector.ProtectAccessToken("dummy-access");
        string refresh = NexusOAuthTokenProtector.ProtectRefreshToken("dummy-refresh");
        if (access.Length == 0 || refresh.Length == 0)
            throw new InvalidOperationException("Could not protect the dummy token fixture.");

        var preserved = new Dictionary<string, string>
        {
            { "NexusOAuthAccessTokenProtected", access },
            { "NexusOAuthRefreshTokenProtected", refresh },
            { "NexusOAuthExpiresAtUtc", "2099-01-01T00:00:00Z" },
            { "WindowX", "70" },
            { "WindowY", "80" },
            { "WindowWidth", "1000" },
            { "WindowHeight", "720" },
            { "WindowMaximized", "False" },
            { "EnableNexusIntegration", "True" },
            { "LastSeenReleaseNoticeVersion", "2.0.0" },
            { "ManagerNexusModId", "42" },
            { "GameBitness", "x86" },
            { "SkipHarmonyDependencyCheck", "True" },
            { "UnknownSetting", "keep=this" }
        };
        File.WriteAllLines(ini, preserved.Select(pair => pair.Key + "=" + pair.Value)
            .Concat(new[] { "GamePath=" + gameExe, "DevMode=False", "LogLevel=Info" }));

        var service = new SettingsService();
        AppSettings settings = service.Load();
        if (settings.WindowX != 70 || settings.NexusOAuthTokens.AccessToken != "dummy-access")
            throw new InvalidOperationException("Manager did not load the seeded standard-layout INI.");
        settings.DevMode = true;
        settings.LogLevel = "Debug";
        settings.AutoLoadSaveSlot = 5;
        settings.AutoLoadSaveIdentity = "VQ0/fixtureSaveIdentity=";
        WriteLaunchSettings(service, settings);

        var expected = new Dictionary<string, string>(preserved)
        {
            { "GamePath", gameExe },
            { "DevMode", "True" },
            { "LogLevel", "Debug" },
            { "DarkMode", "True" },
            { "DebugLogScope", "Mod" },
            { "AutoCondenseSaves", "ask" },
            { "SaveBackupRetention", "10" },
            { "IgnoreOrderChecks", "False" },
            { "AutoLoadSaveSlot", settings.AutoLoadSaveSlot.ToString() },
            { "AutoLoadSaveIdentity", settings.AutoLoadSaveIdentity }
        };
        var actual = File.ReadAllLines(ini).Where(line => line.Length > 0 && !line.StartsWith("#"))
            .Select(line => line.Split(new[] { '=' }, 2))
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.OrdinalIgnoreCase);
        string[] mismatches = expected.Keys.Where(key => !actual.ContainsKey(key) || actual[key] != expected[key]).ToArray();
        if (mismatches.Length > 0)
        {
            Console.Error.WriteLine("FAIL standard-layout launch INI, missing or changed: " + string.Join(", ", mismatches));
            return 1;
        }

        AppSettings reopened = new SettingsService().Load();
        if (reopened.WindowX != 70 || !reopened.EnableNexusIntegration ||
            reopened.AutoLoadSaveSlot != settings.AutoLoadSaveSlot || reopened.AutoLoadSaveIdentity != settings.AutoLoadSaveIdentity ||
            reopened.NexusOAuthTokens.AccessToken != "dummy-access" ||
            reopened.NexusOAuthTokens.RefreshToken != "dummy-refresh")
        {
            Console.Error.WriteLine("FAIL Manager settings did not survive reopening.");
            return 1;
        }
        Console.WriteLine("PASS standard-layout launch INI retained {0} settings and wrote {1} launch keys.",
            preserved.Count, expected.Count - preserved.Count);
        return 0;
    }
}
