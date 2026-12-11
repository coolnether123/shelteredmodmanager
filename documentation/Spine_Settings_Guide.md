# Spine settings UI

This reference covers Spine setting widgets and metadata. Follow [Settings and persistence](SETTINGS.md#add-settings-to-a-plugin) to register and load a settings holder.

## Namespaces

```csharp
using ModAPI.Spine;
using ModAPI.Attributes; // ModConfiguration only
```

`ModSettingAttribute` and `ModSettingPresetAttribute` are in `ModAPI.Spine`. `ModConfigurationAttribute` is optional metadata; the loader does not require it to discover an attributed settings holder.

## Visibility modes

`ModSettingAttribute.Mode` defaults to `SettingMode.Advanced`.

| Mode | Simple view | Advanced view |
| --- | --- | --- |
| `Simple` | Visible | Visible |
| `Advanced` | Hidden | Visible |
| `Both` | Visible | Visible |

If a setting is missing, clear search and category filters before changing its mode.

## Widget selection

Spine infers a widget from the member type unless `ModSettingAttribute.Type` selects one. `SettingType` supports Boolean, integer, floating-point, string, enum, color, button, header, spacer, numeric input, keybind, and choice widgets.

Common metadata is:

| Field | Effect |
| --- | --- |
| `LabelKey`, `TooltipKey` | Resolve translated text while `Label` and `Tooltip` remain fallbacks |
| `Category`, `SortOrder` | Group and order rows |
| `DependsOnId` | Disable a row until another Boolean setting is true |
| `ControlsChildVisibility` | Hide dependent rows while the controlling Boolean is false |
| `RequiresRestart` | Show the restart requirement |
| `TrueLabel`, `FalseLabel` | Replace the default `ON` and `OFF` text |
| `ActionLabel` | Set button text for a method setting |
| `Placeholder` | Set empty string input text |

## Numeric controls

```csharp
using ModAPI.Spine;

public sealed class Example
{
    [ModSetting(
        "Pregnancy duration",
        Min = 1f,
        Max = 14f,
        StepSize = 0.5f,
        FineStepSize = 0.25f,
        LargeStepSize = 2f,
        ValueFormat = "0.##",
        UnitSuffix = " days")]
    public float PregnancyDurationDays = 4f;
}
```

Slider dragging is granular by default. Set `SliderStepMode = SliderStepMode.Stepped` to snap dragging to `StepSize`.

- `FineStepSize` controls the normal step buttons.
- `LargeStepSize` applies while Shift is held.
- `ShowValueInput` controls direct numeric text entry.
- `ShowStepperButtons` controls the increment and decrement buttons.

## Callbacks and choices

`OnChanged`, `VisibilityMethod`, `ValidateMethod`, and `OptionsSource` contain member names on the settings object. Keep those methods and properties when trimming unused code because the scanner resolves them by reflection.

```csharp
using ModAPI.Spine;

public sealed class Example
{
    [ModSetting(
        "Alert sound",
        Type = SettingType.Choice,
        OptionsSource = nameof(GetAlertSounds),
        OnChanged = nameof(OnAlertSoundChanged))]
    public string AlertSound = "Bell";

    private string[] GetAlertSounds()
    {
        return new[] { "Bell", "Chime" };
    }

    private void OnAlertSoundChanged()
    {
        // Update the sound used by the mod.
    }
}
```

Use `ModSettingPresetAttribute` to declare named values:

```csharp
using ModAPI.Spine;

public sealed class Example
{
    [ModSetting("Enemy health")]
    [ModSettingPreset("Easy", 50)]
    [ModSettingPreset("Normal", 100)]
    [ModSettingPreset("Hard", 250)]
    public int EnemyHealth = 100;
}
```

## Per-save settings

Set `Scope = SettingsScope.PerSave` for a value that belongs to the active save. `CarryOverToNewGamePlus` and `NewGamePlusMerge` control New Game Plus migration.

Use `IPluginContext.SaveSystem` instead when the data is runtime state rather than a player-facing setting.

## Raw providers

Implement `ISettingsProvider` only when the plugin must supply its own setting definitions. The loader wraps a raw provider (one that does not implement `ISettingsProvider2`) in a `SettingsController`, loads persisted values and calls `OnSettingsLoaded()` before `Start(...)`, and saves it before the active game save. Do not add your own load call. Implement `ISettingsProvider2` only when the plugin owns loading and saving itself.

## Diagnose scanning

Search `SMM/mod_manager.log` for:

```text
Scanning <TypeName> for settings...
Scan complete for <TypeName>. Found <N> definitions.
OnChanged method '<Name>' not found on type <Type>
VisibilityMethod '<Name>' not found on <Type>
ValidateMethod '<Name>' not found on <Type>
```
