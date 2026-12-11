# How to develop a Harmony patch

This guide covers practical Harmony usage with the current ModAPI stack.

Exact API signatures: [API Signatures Reference](API_Signatures_Reference.md).

## Compatibility matrix

| Scope | Applies To | Status |
|-------|------------|--------|
| Harmony patch workflow and safety practices | Current `ModAPI.dll` | Supported |
| Fluent transpiler helpers | Current `ModAPI.dll` | Supported |
| Detailed IL debugging tools | Current `ModAPI.dll` | Supported |

## 1. Reference setup

Add references to:
- `ModAPI.dll` for Harmony helpers, patch governance, fluent transpiler helpers, and loader lifecycle
- `0Harmony.dll`
- `UnityEngine.dll`
- `Assembly-CSharp.dll` when your patch references Sheltered game target types directly
- `ShelteredAPI.dll` when your patch uses Sheltered-owned helpers or `ShelteredAPI.*` namespaces

`ModAPI.dll` no longer references Sheltered game assemblies. Sheltered-specific patch helpers such as `ShelteredPatterns` are hosted by `ShelteredAPI.dll`.

## 2. Apply patches in `Start(...)`

Patch in `Start(...)`, not in a constructor, so the loader context and logging are ready. Route assembly scans through `PatchRegistry` so ownership and failures appear in patch reports.

```csharp
using ModAPI.Core;
using ModAPI.Harmony;
using HarmonyLib;

public class MyPlugin : IModPlugin, IModShutdown
{
    private IModLogger _log;
    private Harmony _harmony;

    public void Initialize(IPluginContext ctx)
    {
        _log = ctx.Log;
    }

    public void Start(IPluginContext ctx)
    {
        _harmony = new Harmony("yourname.myplugin");
        PatchRegistry.ApplyAssembly(_harmony, GetType().Assembly);
        _log.Info("Harmony patches applied");
    }

    public void Shutdown()
    {
        if (_harmony != null)
            _harmony.UnpatchAll(_harmony.Id);
    }
}
```

## 3. Prefix and postfix template

See the [Quickstart](Quickstart.md#2-write-the-plugin) for a postfix on `ExpeditionMainPanelNew.OnShow`. Use a prefix for work before the original call and a postfix for work after it.

## 4. Fluent transpiler template

Prefer ModAPI's fluent transpiler API over raw opcode edits when possible.

See [Transpiler and debugging](Transpiler_and_Debugging_Guide.md) for a complete transform.

## 5. Patch design rules

- Use a unique Harmony ID such as `author.modname`.
- Prefer Prefix/Postfix over transpilers when they are sufficient.
- Keep each patch focused on one behavior change.
- Use stable anchors such as method calls and known patterns instead of brittle opcode offsets.
- In development, keep validation on with `Build(strict: true, validateStack: true)`.

## 6. Multi-mod compatibility

If several mods need to transpile the same method, prefer `CooperativePatcher` over isolated transpilers.

Benefits:
- explicit patch order
- declared dependencies
- declared conflicts
- better failure isolation

## 7. Debugging

Useful tools in the current stack:
- `RuntimeILInspector` (`F10`) for in-game IL inspection when the decompiler executable is installed
- `TranspilerDebugger` for before/after dumps
- `TranspilerTestHarness` for isolated transform tests
- `RuntimeDebuggerUI` (`F12`) when the decompiler executable is installed
- `UIDebugInspector` (`F11`) for UI investigation when ShelteredAPI is loaded

For a deeper IL workflow, see `documentation/Transpiler_and_Debugging_Guide.md`.

## 8. Common failure modes

- `No match for call ...`: target method changed or overload mismatch
- stack validation failures: replacement logic left the evaluation stack unbalanced
- patch appears inactive: wrong target signature or patch assembly never loaded

When this happens:
1. Confirm the target method signature.
2. Dump before/after IL.
3. Replace brittle instruction chains with stronger anchors.
4. Reduce the patch to the smallest working edit.
