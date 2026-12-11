# Rebuild a mod for SMM 2.0

1. Target .NET Framework 3.5 and reference the 2.0 assemblies from an SMM installation. Keep neutral code on `ModAPI.dll`. Move Sheltered-specific calls to `ShelteredAPI.dll` and its [public facades](ShelteredAPI_Guide.md). The [Quickstart](Quickstart.md) shows the installed DLL paths.
2. Keep the existing package ID and save registration keys so the updated build can find old data. Use `IPluginContext.SaveSystem` for per-save state. Test both a fresh slot and an upgraded save.
3. Set `requiredModApiVersion` to `2.0.0.0` in `About/About.json`. Set `requiredShelteredApiVersion` to `2.0.0.0` if you reference ShelteredAPI. The loader discovers concrete `IModPlugin` classes in `Assemblies/`, so you can remove the legacy `entryType` field.
4. Replace the old DLL in the package. Test the new version alone, then with other mods that patch the same behavior. Check `SMM/mod_manager.log` and the save verification dialog before claiming old-save compatibility.

Use `ManagerBooleanOptions` for Manager Boolean options and `ShelteredScenarios` for scenario registration. Scenario mods can use `ShelteredScenarioAuthoring` for XML and `ShelteredScenarioRuntime` for the active game. Keep editor files and DLLs out of the mod package.

The [shared hooks migration guide](Shared_Mod_Hooks_Migration.md) lists patches that can move to shared events and policies. The [API reference](API_Signatures_Reference.md) lists the current namespaces.
