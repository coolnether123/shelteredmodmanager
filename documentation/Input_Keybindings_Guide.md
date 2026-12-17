# Input keybindings guide

SMM 2.0 moved Sheltered input integrations from `ModAPI.dll` to `ShelteredAPI.dll`. See the canonical [assembly boundary and stability rules](README.md#assembly-boundary); this guide covers the input workflow.

Sheltered Mod Manager v2.0 exposes rebindable controls through a split runtime:

- `ModAPI.dll` owns neutral input contracts: `ModInputAction`, `InputBinding`, `InputActionRegistry`, scroll/touch input service contracts, and action query helpers.
- `ShelteredAPI.dll` owns Sheltered integration: vanilla action registration, `PlatformInput_PC` patches, settings UI, key validation, conflict handling, persistence, and runtime input tuning.

Use `ModAPI.InputActions` when your mod needs a configurable action. Reference `ShelteredAPI.dll` only when you need Sheltered-specific action ids, context lookup, or runtime tuning through `ShelteredAPI.Input.ShelteredInput`.

## Controller navigation

Use `ShelteredAPI.UI.ShelteredMenu` from `SMM/bin/ShelteredAPI.dll` for in-game menus. No direct ModAPI calls are needed for controller support. Standard mod settings already support the pad.

For a custom NGUI window, attach once to its active root. Make each target a child with an enabled BoxCollider and a UIButton click delegate, a UIEventListener click handler or a UIInput. Disable the collider or deactivate the object while the action is unavailable.

```csharp
using ShelteredAPI.UI;

var menu = ShelteredMenu.Attach(window, () => window.SetActive(false));
UIEventListener.Get(applyButton).onClick = go => ApplyChanges();
```

Only the top window handles input. The d-pad or left stick moves the outline. Y cycles through all targets, including overlapping controls. A clicks the selected control. B cancels editing or closes one window. When editing a value, use the directions to pick a character, A to append, X to delete and Y to apply. Deactivate or destroy the root when closing it. `menu.Focused` returns the current target. For a paged window, read `ShelteredMenu.PageDelta` once in Update when `menu.HasFocus` is true. LB returns -1 and RB returns 1. Both pressed together return zero. Use `PreviousPrompt` and `NextPrompt` when `Controller` is true, and keep your existing labels otherwise.

When adding a control to a vanilla panel or the HUD, register the same callback used by its mouse button.

```csharp
ShelteredMenu.RegisterAction(nextArrow, "Next expedition page", ShowNextPage);
```

On a panel, click the right stick (RS) to select a mod action. In the shelter, hold the camera-speed trigger and click RS to open HUD actions. RS alone focuses the camera. Once the list opens, click RS to cycle. A runs the highlighted command and B leaves the list. Registering again replaces that target's handler. Keep each target under its owning panel and hide or disable it when the action is unavailable. The handler should recheck that its target is still valid before changing game state.

## Registering a mod action

Register actions during plugin initialization/startup before players open the Controls UI:

```csharp
using ModAPI.Core;
using ModAPI.InputActions;
using UnityEngine;

public sealed class MyPlugin : IModPlugin
{
    public void Initialize(IPluginContext ctx)
    {
        InputActionRegistry.Register(new ModInputAction(
            id: "com.example.quick_toggle",
            label: "Quick Toggle",
            description: "Toggles the example mod overlay.",
            category: "Mods",
            defaultBinding: new InputBinding(KeyCode.None, KeyCode.None)));
    }

    public void Start(IPluginContext ctx) { }
}
```

Action ids should be stable, unique, and namespaced to your mod id. Changing an action id breaks persisted user bindings for that action.

## Reading input

Read actions by id instead of calling Unity input directly:

```csharp
using ModAPI.InputActions;

public static class Example
{
    public static void Poll(System.Action toggleOverlay)
    {
        if (InputActionRegistry.IsDown("com.example.quick_toggle"))
        {
            toggleOverlay();
        }
    }
}
```

Available query helpers:

- `InputActionRegistry.IsDown(actionId)`
- `InputActionRegistry.IsHeld(actionId)`
- `InputActionRegistry.IsUp(actionId)`
- `InputActionRegistry.TryGetBinding(actionId, out binding)`

## Controls UI

ShelteredAPI registers vanilla Sheltered actions and displays all registered actions in the in-game Controls screen.

The provider listens for late `InputActionRegistry.OnActionRegistered` events. If a plugin registers an action after ShelteredAPI bootstrap, persisted bindings are loaded for that action and the cached settings definitions are invalidated so it can appear the next time the Controls UI is built.

Built-in Sheltered actions are grouped ahead of mod actions. Third-party actions appear under the Mods keybindings section unless they use a recognized Sheltered category.

## Validation and conflicts

ShelteredAPI applies this pipeline for binding changes:

1. Validate the requested key.
2. Normalize duplicate primary/secondary slots on the same action.
3. Detect conflicts across registered actions.
4. Prompt for override/cancel when UI is available.
5. Apply and persist the resulting binding.

Reserved system keys are rejected for user rebinding. `KeyCode.None` is accepted to clear a slot. Default bindings can still use keys that would be unsafe for arbitrary user assignment, such as vanilla `Escape` behavior.

Same-context conflicts can be overridden. Cross-context conflicts are treated more conservatively and recommend canceling unless the user explicitly overrides.

## Persistence

Bindings are stored in `ModPrefs` with the `ShelteredAPI.Keybind.` prefix. `ShelteredKeybindPersistenceGuard` saves on runtime shutdown paths, and the Controls UI also persists changed bindings.

Because bindings are global preferences, do not encode save-slot-specific behavior into action ids.

## Vanilla Sheltered input

ShelteredAPI maps vanilla `PlatformInput.InputButton` and `PlatformInput.MenuInputButton` values to registered actions and patches `PlatformInput_PC` button/axis reads. This makes vanilla controls and mod controls share the same registry, conflict policy, and persistence path.

The optional scenario editor can temporarily own gameplay input. Editor-owned patches perform that blocking while an authoring session is active; ShelteredAPI's ordinary input implementation does not contain an editor-state branch.

## Runtime tuning

Sheltered runtime tuning is exposed through `ShelteredInput`:

- Zoom speed
- Touchpad movement speed
- Mouse scroll speed

```csharp
using ShelteredAPI.Input;

public static class Example
{
    public static void TuneInput()
    {
        ShelteredInput.ZoomSpeed = 1.25f;
        ShelteredInput.TouchpadMovementSpeed = ShelteredInput.DefaultTouchpadMovementSpeed;
        ShelteredInput.MouseScrollSpeed = ShelteredInput.NormalizeSpeedScale(1.1f, ShelteredInput.DefaultMouseScrollSpeed);
    }
}
```

These values are persisted by the Controls provider when changed through the settings UI and applied when settings load.

## Sheltered-specific helpers

Most mods do not need Sheltered-specific input APIs. When needed:

- `ShelteredInput.EnsureReady()` registers vanilla Sheltered actions and loads persisted keybinds.
- `ShelteredInput.RegisterVanillaActions()` registers the vanilla catalog without forcing provider load.
- `ShelteredInput.GetContextForActionId(actionId)` returns the Sheltered conflict/validation context for known Sheltered action ids.
- `ShelteredInputActions.IsShelteredAction(actionId)` is a lightweight action-id helper.

Implementation details such as the keybind provider, validation policy, conflict resolver, PlatformInput patches, capture listener, and conflict dialog are internal.
