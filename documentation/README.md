# Sheltered Mod Manager documentation

Start with the [Quickstart](Quickstart.md). It builds and packages a plugin with a Harmony patch, a setting and a counter that persists per save.

## Guides

1. [Plugin lifecycle and packaging](how%20to%20develop%20a%20plugin.md)
2. [Core ModAPI services](ModAPI_Developer_Guide.md)
3. [Settings and per-save data](SETTINGS.md), then [advanced Spine settings](Spine_Settings_Guide.md)
4. [Choosing a ShelteredAPI facade](ShelteredAPI_Guide.md), [events](Events_Guide.md) and [keybindings](Input_Keybindings_Guide.md) and [controller navigation](Input_Keybindings_Guide.md#controller-navigation)
5. [Harmony patches](how%20to%20develop%20a%20patch%20with%20harmony.md), [shared mod hooks](Shared_Mod_Hooks_Guide.md) and [transpiler debugging](Transpiler_and_Debugging_Guide.md)
6. Pick the guide for your feature. [Content registration](ShelteredAPI_Content_Guide.md), [data-only content packs](Content_Workshop_Guide.md), [characters](ShelteredAPI_Characters_Guide.md), [UI and stores](ShelteredAPI_Runtime_UI_Stores_Guide.md) and [custom scenarios](Custom_Scenarios_Guide.md).
7. [Troubleshoot a plugin](API_Troubleshooting.md)

## Reference

Use the [API reference](API_Signatures_Reference.md) to find namespaces and entry points. The XML files shipped beside the DLLs supply IntelliSense documentation for individual members.

### Assembly boundary

| Your plugin uses | Reference |
| --- | --- |
| Plugin lifecycle, settings, ordinary per-save data, neutral actors or input | `SMM/ModAPI.dll` |
| Sheltered content, saves, events, UI, characters, maps, queues or scenarios | Also add `SMM/bin/ShelteredAPI.dll` |
| Harmony | Also add `SMM/bin/0Harmony.dll` |
| Vanilla types | Also add `Assembly-CSharp.dll` from the game's Managed folder |
| Unity types | Also add `UnityEngine.dll` from the same Managed folder |

Set **Copy Local** to **False** for those references. Prefer the public ShelteredAPI facades for game integration. The scenario editor is a separate application.

## API status

The 2.0 assembly split is supported. Runtime UI, stores, cooking stations, map helpers, queues and support bundles are in preview. Scenario registration, XML and code authoring, playback, runtime bindings and scoring snapshots are supported.

## Upgrading to 2.0

- [Player upgrade guide](SMM_2.0_Migration.md)
- [Modder migration guide](For_Modders_2.0_API_Migration.md)
- [Known issues](Known_Issues.md) and [2.0 release notes](Release_2.0.md)
