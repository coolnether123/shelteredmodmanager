# ModAPI transpiler and debugging guide

The transpiler source is under `ModAPI/Harmony/Transpilers`. Its public types use the `ModAPI.Harmony` namespace.

Canonical signatures: [API Signatures Reference](API_Signatures_Reference.md).

## Compatibility matrix

| Scope | Applies To | Status |
|-------|------------|--------|
| Transpiler workflow and diagnostics | Current `ModAPI.dll` | Supported |
| Intent API helpers | Current `ModAPI.dll` | Supported |
| Cooperative transpiler pipeline | Current `ModAPI.dll` | Supported |

## 1. Recommended workflow

1. Start with `FluentTranspiler.For(...)`.
2. Match using explicit anchors.
3. Apply the smallest safe edit.
4. Build with validation.
5. Inspect runtime/diff diagnostics if behavior changes unexpectedly.

Minimal template:

```csharp
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using ModAPI.Harmony;

public static class PlannerTranspiler
{
    public static IEnumerable<CodeInstruction> ReplaceCall(
        IEnumerable<CodeInstruction> instructions, MethodBase original, ILGenerator il,
        MethodInfo oldCall, MethodInfo replacement)
    {
        return FluentTranspiler.For(instructions, original, il)
            .MatchCall(oldCall)
            .ReplaceWithCall(replacement)
            .Build(strict: true, validateStack: true);
    }
}
```

## 2. Core types

- `FluentTranspiler`: primary match/edit API
- `IntentAPI`: high-level helpers such as `ChangeConstant` and `RemoveCall`
- `ForCall(...)`: call-site recipes such as `ReplaceWith` and `ReplaceAllWith`
- `StackSentinel`: stack validation during build
- `CooperativePatcher`: ordered multi-mod transpiler composition
- `TranspilerDebugger`: before/after dumps and diagnostics
- `TranspilerTestHarness`: isolated testing without launching the game

## 3. Matching correctly

Use the strongest anchor available:
- method calls
- field loads/stores
- distinctive constant patterns
- short instruction sequences

`SearchMode` matters:
- `Start`: reset matcher to index 0 and search forward
- `Current`: search from the current index
- `Next`: advance one instruction and search forward

Typical pattern:

Search in order by matching the first call with `SearchMode.Start` and the second with `SearchMode.Next`.

## 4. Edit APIs

Common calls:
- `ReplaceWith(...)`
- `ReplaceWithCall(...)`
- `ReplaceSequence(...)`
- `ReplaceAll(...)`
- `ForCall(...).ReplaceAllWith(...)`
- `ReplaceAllPatterns(...)`
- `WithTransaction(...)`

`ReplaceAllPatterns(...)` is especially useful when you need to replace every known IL shape for the same behavior.

## 5. Intent API

Intent helpers reduce opcode choreography:

Use `ForCall(...).ReplaceWith(...)` for one call site or `ForCall(...).ReplaceAllWith(...)` for every matching site. Use `ChangeConstant` or `ChangeConstantAll` for numeric operands and `RemoveCall` for call removal.

Use them when an intent helper can express the change. `ReplaceWith` reports an ambiguous match instead of silently taking the first call. `RedirectCall`, `RedirectCallAll`, and `ReplaceAllCalls` still compile but are obsolete.

## 6. Validation

Default guidance:
- development: `Build(strict: true, validateStack: true)`
- compatibility-sensitive patches: keep stack validation on
- only relax strictness when you have a concrete reason and have inspected the result

## 7. Cooperative patching

When multiple mods need to transpile the same method, prefer `CooperativePatcher`.

Benefits:
- ordered registration
- dependency constraints
- conflict declarations
- easier diagnostics when one participant fails

## 8. Debugging

Useful tools:
- `RuntimeILInspector` (`F10`) when the decompiler executable is installed
- `TranspilerDebugger`
- `TranspilerTestHarness`
- `RuntimeDebuggerUI` (`F12`) when the decompiler executable is installed
- `UIDebugInspector` (`F11`) when ShelteredAPI is loaded and patch results appear in the UI

When a transpiler misbehaves:
1. dump original IL
2. confirm the anchor still exists
3. reduce the edit to the smallest reproducer
4. re-enable validation if it was disabled

## 9. Common failure modes

- no match found: target method changed or overload mismatch
- invalid stack: replacement left pushes/pops unbalanced
- wrong branch behavior: replaced region contained branch destinations
- silent no-op: wrong target method or patch assembly never loaded

In practice, the safest fixes are usually:
- use stronger anchors
- edit a smaller region
- replace a call instead of rewriting a broad block
