# Quickstart

Build a plugin that counts visits to the expedition planner in each save. A mod setting controls whether the plugin counts a visit and writes it to the log.

## 1. Create the project

Install SMM 2.0, then install Visual Studio 2022 with the .NET desktop development tools and .NET Framework 3.5 targeting pack. Create an empty folder named `PlannerVisits` outside the game directory. Save this as `PlannerVisits.csproj`.

```xml
<Project ToolsVersion="Current" DefaultTargets="Build" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <AssemblyName>PlannerVisits</AssemblyName>
    <TargetFrameworkVersion>v3.5</TargetFrameworkVersion>
    <OutputPath>bin\</OutputPath>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="PlannerVisits.cs" />
    <Reference Include="System" />
    <Reference Include="ModAPI"><HintPath>$(GameRoot)\SMM\ModAPI.dll</HintPath><Private>False</Private></Reference>
    <Reference Include="0Harmony"><HintPath>$(GameRoot)\SMM\bin\0Harmony.dll</HintPath><Private>False</Private></Reference>
    <Reference Include="Assembly-CSharp"><HintPath>$(ManagedDir)\Assembly-CSharp.dll</HintPath><Private>False</Private></Reference>
    <Reference Include="UnityEngine"><HintPath>$(ManagedDir)\UnityEngine.dll</HintPath><Private>False</Private></Reference>
  </ItemGroup>
  <Import Project="$(MSBuildToolsPath)\Microsoft.CSharp.targets" />
</Project>
```

## 2. Write the plugin

Save this as `PlannerVisits.cs`.

```csharp
using HarmonyLib;
using ModAPI.Core;
using ModAPI.Harmony;
using ModAPI.Spine;

public sealed class PlannerVisits : IModPlugin, IModShutdown
{
    private const string ModId = "example.plannervisits";
    private static PlannerVisits _instance;
    private IPluginContext _context;
    private Harmony _harmony;
    private VisitState _state;

    public readonly VisitSettings Settings = new VisitSettings();

    public void Initialize(IPluginContext context)
    {
        _context = context;
        _state = context.SaveSystem.RegisterModData<VisitState>("visits");
    }

    public void Start(IPluginContext context)
    {
        _instance = this;
        _harmony = new Harmony(ModId);
        PatchRegistry.ApplyAssembly(_harmony, typeof(PlannerVisits).Assembly);
        context.Log.Info("Planner Visits loaded");
    }

    public void Shutdown()
    {
        if (_harmony != null)
            _harmony.UnpatchAll(ModId);
        _instance = null;
    }

    public sealed class VisitSettings
    {
        [ModSetting("Count planner visits", Mode = SettingMode.Simple)]
        public bool CountVisits = true;
    }

    public sealed class VisitState
    {
        public int Visits;
    }

    [HarmonyPatch(typeof(ExpeditionMainPanelNew), nameof(ExpeditionMainPanelNew.OnShow))]
    [PatchPolicy(PatchDomain.UI, "Count expedition planner visits")]
    private static class PlannerOpened
    {
        private static void Postfix()
        {
            PlannerVisits plugin = _instance;
            if (plugin == null || !plugin.Settings.CountVisits)
                return;

            plugin._state.Visits++;
            plugin._context.Log.Info("Planner visits: " + plugin._state.Visits);
        }
    }
}
```

The loader reads the `Settings` holder after `Initialize`. The save system serializes the public fields of `VisitState` when the player saves and restores those fields in place on load. Keep the key `visits` stable across updates.

## 3. Build and package

In Developer PowerShell for Visual Studio 2022, run this from the project folder. Set `$game` to your install. For Epic, use `ShelteredWindows64_EOS_Data\Managed` in the second line.

```powershell
$game = 'C:\Program Files (x86)\Steam\steamapps\common\Sheltered'
$managed = Join-Path $game 'Sheltered_Data\Managed'
MSBuild.exe PlannerVisits.csproj "/p:GameRoot=$game" "/p:ManagedDir=$managed"
```

Create the following folder layout. Copy `bin\PlannerVisits.dll` from the build into `Assemblies`.

```text
<game>/mods/PlannerVisits/
  About/About.json
  Assemblies/PlannerVisits.dll
```

Save this as `About/About.json`. When publishing your own mod, use your own unique ID here and in the C# code.

```json
{
  "id": "example.plannervisits",
  "name": "Planner Visits",
  "version": "1.0.0",
  "authors": ["Your name"],
  "description": "Counts expedition planner visits per save.",
  "requiredModApiVersion": "2.0.0.0"
}
```

To share the mod, zip the `PlannerVisits` folder with its `About` and `Assemblies` directories. The game and SMM DLLs come from the player's installation.

## 4. Test in game

1. Enable Planner Visits in the Manager. Start the game and check `SMM/mod_manager.log` for `Planner Visits loaded`.
2. Load a disposable save and open the expedition planner. Look for a `Planner visits:` message in the log.
3. Save, exit, reload that slot and open the planner again. The count should continue. Try a fresh slot to confirm it has its own count.
4. Turn off **Count planner visits** in the in-game mod settings. Open the planner again and check that it produces no new visit message.

Next, read the [plugin lifecycle guide](how%20to%20develop%20a%20plugin.md) and work through the [modder guides](README.md#guides).

The project, code, manifest and test order follows the [SMAPI first-mod guide](https://stardewvalleywiki.com/Modding:Modder_Guide/Get_Started#Create_a_basic_mod).
