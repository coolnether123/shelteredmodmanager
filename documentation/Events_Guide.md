# ModAPI and ShelteredAPI events guide
## Current v2.0 line

SMM 2.0 moved Sheltered event APIs from `ModAPI.dll` to `ShelteredAPI.dll`. See the canonical [assembly boundary and stability rules](README.md#assembly-boundary), and use [API Signatures Reference](API_Signatures_Reference.md) for current signatures.

## Compatibility matrix

| Scope | Applies To | Status |
|-------|------------|--------|
| Sheltered gameplay/UI events and scheduler examples | Current `ShelteredAPI.dll` under `ShelteredAPI.Events` | Supported |
| Inter-mod communication examples | Current `ModAPI.dll` | Supported |

## 1. Event systems

Available event systems:

| System | Purpose | Location |
|--------|---------|----------|
| `ShelteredEvents` | Sheltered game/UI/faction lifecycle and time scheduler | `ShelteredAPI.Events.ShelteredEvents` in `ShelteredAPI.dll` |
| `ModEventBus` | Inter-mod custom events | `ModAPI.Events.ModEventBus` in `ModAPI.dll` |
| `ModAPIRegistry` | Service discovery | `ModAPI.Core.ModAPIRegistry` |
| `ShelteredSaveEvents` | Sheltered custom save lifecycle | `ShelteredAPI.Saves.ShelteredSaveEvents` in `ShelteredAPI.dll` |

Use `ShelteredEvents` for gameplay/UI lifecycle hooks. Use `ShelteredSaveEvents` only when you are integrating with the expanded save-slot system itself.

## 2. `ShelteredEvents`

Use `ShelteredEvents` for Sheltered event APIs. Reference both `ModAPI.dll` and `ShelteredAPI.dll`; if your handlers mention Sheltered game types such as `SaveData`, `EncounterCharacter`, `BasePanel`, or `ExplorationParty`, also reference `Assembly-CSharp.dll`.

Events:

`ShelteredEvents` exposes `NewDay`, `SixHourTick` and `StaggeredTick` for time, `BeforeSave`, `BeforeLoadSceneContents`, `AfterLoad`, `SessionStarted` and `NewGame` for save/session boundaries, and `CombatStarted`, `PartyReturned`, `FactionSpawned`, `FactionZoneGrew` and `FactionTerritoryChanged` for gameplay.

Time events and named trigger registration are exposed through the same facade.

Example:

```csharp
using ModAPI.Core;
using ShelteredAPI.Events;

public class MyMod : IModPlugin, IModShutdown
{
    private const string TriggerId = "com.mymod.economy.tick";
    private IPluginContext _ctx;

    public void Initialize(IPluginContext ctx)
    {
        _ctx = ctx;
    }

    public void Start(IPluginContext ctx)
    {
        ShelteredEvents.NewDay += OnNewDay;
        ShelteredEvents.RegisterTimeTrigger(
            TriggerId,
            50,
            TimeTriggerCadence.SixHour,
            OnEconomyTick);
    }

    public void Shutdown()
    {
        ShelteredEvents.NewDay -= OnNewDay;
        ShelteredEvents.UnregisterTimeTrigger(TriggerId);
    }

    private void OnNewDay(int day)
    {
        _ctx.Log.Info("Day " + day);
    }

    private void OnEconomyTick(TimeTriggerBatch batch)
    {
        _ctx.Log.Info("Tick seq=" + batch.Sequence);
    }
}
```

## 3. Time triggers

Use `ShelteredEvents` when you want explicit named trigger registration and priority ordering in Sheltered runtime time.

Typical APIs:

Use `ShelteredEvents.RegisterTimeTrigger` with a trigger ID and optionally a priority, cadence and callback. `ShelteredEvents.GetTimeTriggerPriorityList` returns the registered triggers for a cadence. `ShelteredEvents.UnregisterTimeTrigger` removes a registration by ID. `ShelteredEvents.ConfigureStaggeredTimeRange` sets the shared range for staggered ticks.

The example above registers one named six-hour trigger and removes it during shutdown.

## 4. UI events

Use `ShelteredEvents` when you need Sheltered panel lifecycle hooks without adding your own Harmony patches.

Available events:

Use `ShelteredEvents.PanelOpened`, `ShelteredEvents.PanelClosed`, `ShelteredEvents.PanelResumed` or `ShelteredEvents.PanelPaused` for panel transitions. `ShelteredEvents.ButtonClicked` passes the button GameObject and its name.

Use the named-handler and shutdown pattern from the first example when you subscribe to UI events.

## 5. Save lifecycle events

The Sheltered custom saves layer exposes additional save/load events under `ShelteredAPI.Saves.ShelteredSaveEvents`.
Reference `ShelteredAPI.dll` for these APIs.

Common ones:
- `BeforeSave`
- `AfterSave`, once after a successful expanded-slot XML write, including writes through `ShelteredSaves`. Failed writes and metadata-only calls do not raise it.
- `BeforeLoad`
- `AfterLoad`
- `PageChanged`
- `ReservationChanged`

Use these when you are integrating with the expanded save-slot system rather than the base gameplay lifecycle.

Use the named-handler and shutdown pattern from the first example when you subscribe to save events.

## 6. Inter-mod communication

### `ModEventBus`

Use `ModEventBus` for broadcast-style communication:

```csharp
using System;
using ModAPI.Events;

public static class QuestEvents
{
    private const string Topic = "Author.Quests.Completed";

    public static void Subscribe(Action<string> handler)
    {
        ModEventBus.Subscribe(Topic, handler);
    }

    public static void Publish(string questId)
    {
        ModEventBus.Publish(Topic, questId);
    }

    public static void Unsubscribe(Action<string> handler)
    {
        ModEventBus.Unsubscribe(Topic, handler);
    }
}
```

### `ModAPIRegistry`

Use `ModAPIRegistry` for service discovery:

```csharp
using ModAPI.Core;

public interface IQuestApi
{
    bool IsComplete(string questId);
}

public static class QuestApi
{
    public static void Register(IQuestApi implementation)
    {
        ModAPIRegistry.RegisterAPI<IQuestApi>("example.quests.api", implementation, "example.quests");
    }

    public static bool TryGet(out IQuestApi api)
    {
        return ModAPIRegistry.TryGetAPI<IQuestApi>("example.quests.api", out api);
    }
}
```

## 7. Home-shelter provider lifecycle

Home-shelter placement is a shared `ShelteredMap` provider pattern, not an event bus contract. ShelteredAPI owns the `ExpeditionMap` generation hooks that consume the winning placement; provider mods should not patch those map-generation callsites directly. A mod that can choose the player home position should register an `IHomeShelterPlacementProvider`; its result must include at least one world, grid, or map-pixel coordinate. RBP is an example provider; consumers should read the shared `ShelteredMap` position snapshots instead of depending on RBP-specific APIs.

Provider sketch:

```csharp
using ModAPI.Core;
using ShelteredAPI.Map;

public sealed class MyHomeProvider : IModPlugin, IModShutdown
{
    private const string SourceId = "com.mymod.home";
    private const string ProviderId = "primary-home-shelter";
    private readonly IHomeShelterPlacementProvider _provider = new MyPlacementProvider();

    public void Initialize(IPluginContext ctx) { }

    public void Start(IPluginContext ctx)
    {
        ShelteredMap.RegisterHomeShelterPlacementProvider(new HomeShelterPlacementProviderRegistration
        {
            SourceId = SourceId,
            ProviderId = ProviderId,
            Priority = 100,
            Provider = _provider
        });
    }

    public void Shutdown()
    {
        ShelteredMap.UnregisterHomeShelterPlacementProvider(SourceId, ProviderId);
        ShelteredMap.ClearHomeShelterPositions(SourceId);
        ShelteredMap.ClearPolicies(SourceId);
    }

    private sealed class MyPlacementProvider : IHomeShelterPlacementProvider
    {
        public bool TryResolve(HomeShelterPlacementContext context, out HomeShelterPlacementResult result)
        {
            ExpeditionMapGridPosition grid = GetProviderChosenGrid(context);
            if (!context.IsHomeShelterPlacementEligible(grid))
            {
                result = null;
                return false;
            }

            result = new HomeShelterPlacementResult
            {
                GridPosition = grid,
                GenerateStartingLocations = true,
                MinimumEdgeDistanceInCells = 1,
                SourceReason = "resolved by provider"
            };
            return true;
        }

        private static ExpeditionMapGridPosition GetProviderChosenGrid(HomeShelterPlacementContext context)
        {
            // Provider-owned placement logic goes here.
            return new ExpeditionMapGridPosition(context.MapWidth / 2, context.MapHeight / 2);
        }
    }
}
```

Set `WorldPosition`, `GridPosition`, or `MapPosition` to the coordinate your provider owns; `ShelteredMap` exposes the resolved position to consumers through copied snapshots. Providers that keep save-compatibility state can set `ResolutionListener` on the registration to be notified after ShelteredAPI accepts and publishes their result.

Consumer sketch:

```csharp
using ShelteredAPI.Map;

public static class Example
{
    public static void ReadHome()
    {
        HomeShelterPositionSnapshot home;
        if (ShelteredMap.TryGetActiveHomeShelter(out home) ||
            ShelteredMap.TryGetPrimaryHomeShelter(out home))
        {
            if (home.HasWorldPosition)
            {
                ExpeditionMapWorldPosition world = home.WorldPosition;
            }

            if (home.HasGridPosition)
            {
                ExpeditionMapGridPosition grid = home.GridPosition;
            }

            if (home.HasMapPosition)
            {
                ExpeditionMapPixelPosition map = home.MapPosition;
            }
        }
    }
}
```

Use `SessionStarted`, `NewGame`, `AfterLoad`, or lazy reads from your own map-facing workflow as timing boundaries. Startup and scene transitions can still produce no active home snapshot; treat a failed `TryGet...` call as "not available yet", not as an error.

## 8. Best practices

- Subscribe in `Start(...)`, not constructors.
- Unsubscribe in `Shutdown()` if your mod implements `IModShutdown`.
- Keep handlers lightweight.
- Use unique IDs for triggers and registry keys.
- Prefer named callbacks over anonymous lambdas when you need clean unsubscription.
- Use `ISaveSystem.RegisterModData(...)` for neutral persisted state instead of static globals.

## 9. Troubleshooting

When events do not fire:
1. confirm your plugin reached `Start(...)`
2. confirm registration/subscription code executed
3. search the log for `Trigger callback threw for '<trigger id>'` or other callback errors
4. confirm the game state reached the expected lifecycle boundary
5. if using triggers, inspect `ShelteredEvents.GetTimeTriggerPriorityList(...)` for your cadence

## Subscriber failures

Game, UI, faction, inter-mod and static lifecycle events invoke each subscriber in registration order. A throwing subscriber no longer prevents later subscribers from running. ModAPI attributes the warning to the subscriber target assembly, or the declaring assembly for a static method, and warns once per handler and event. Public event signatures are unchanged.

See [Shared mod hooks](Shared_Mod_Hooks_Guide.md) for composable speed, body access, panel events, death, timed wear, expedition ticks and map sizes, and [per-mod migration](Shared_Mod_Hooks_Migration.md).
