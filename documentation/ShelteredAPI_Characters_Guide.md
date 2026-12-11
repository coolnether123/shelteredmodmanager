# ShelteredAPI actors and characters

SMM 2.0 moved Sheltered-specific character access out of ModAPI. See the canonical [assembly boundary and typed escape-hatch rule](README.md#assembly-boundary) before choosing an API.

This guide covers the actor system exposed through:

Use `IPluginContext.Actors`.

Live character proxy `Data` reads the current body, gender, skin color and hair color. Edits write back on the character tick. `MeshId` selects a body and its gender; an `IsMale` edit without a body edit selects the standard body for that gender and the character's age group. Invalid or unavailable bodies leave the current body in place. Color edits update both the live mesh and the character's saved color fields.

## 1. Getting started

```csharp
using System;
using ModAPI.Actors;
using ModAPI.Core;
using ShelteredAPI.Actors;
using ShelteredAPI.Characters.Abstractions;

public class MyMod : IModPlugin
{
    private IActorSystem _actors;

    public void Initialize(IPluginContext ctx)
    {
        _actors = ctx.Actors;
    }

    public void Start(IPluginContext ctx)
    {
    }
}
```

## 2. Actor identity

Every actor uses a typed `ActorId`:

```csharp
using ModAPI.Actors;

public static class Example
{
    public static ActorId CreateCitizenId()
    {
        return new ActorId(ActorKind.Citizen, 1, "mymod");
    }
}
```

- `Kind` prevents collisions between players, visitors, factions, and synthetic actors.
- `Domain` is the mod namespace for custom actor spaces.
- `LocalId` is stable inside that `(Kind, Domain)` scope.

Sheltered character actors can be addressed without depending on the internal
mirror rules:

```csharp
using ModAPI.Actors;
using ModAPI.Core;
using ShelteredAPI.Actors;
using ShelteredAPI.Characters.Abstractions;

public static class Example
{
    public static void IdentifyCharacters(IPluginContext ctx, int uniqueMemberId, int uniqueVisitorId, int uniqueCharacterId)
    {
        ActorId alice = ShelteredActors.FamilyMemberActorId(uniqueMemberId);
        ActorId visitor = ShelteredActors.VisitorActorId(uniqueVisitorId);
        ActorId synthetic = ShelteredActors.SyntheticCharacterActorId(uniqueCharacterId, "mymod");

        ICharacterProxy character;
        if (ShelteredActors.TryGetCharacter(alice, out character))
        {
            ctx.Log.Info(character.Name);
        }
    }
}
```

## 3. Creating actors

```csharp
using ModAPI.Actors;

public static class Example
{
    public static void CreateCitizen(IActorSystem actors)
    {
        var actor = actors.Create(new ActorCreateRequest
        {
            Kind = ActorKind.Citizen,
            Domain = "mymod",
            LifecycleState = ActorLifecycleState.Registered,
            PresenceState = ActorPresenceState.Offscreen,
            Flags = ActorFlags.Persistent | ActorFlags.Synthetic,
            Origin = new ActorOrigin
            {
                SourceModId = "mymod",
                SourceKey = "mymod.citizen.1",
                Generator = "worldgen"
            }
        });
    }
}
```

## 4. Built-in components

Profile data:

```csharp
using ModAPI.Actors;

public static class Example
{
    public static void SetProfile(IActorSystem actors, IActorRecord actor)
    {
        actors.Set(actor.Id, new ActorProfileComponent
        {
            FirstName = "Aria",
            LastName = "Stone",
            Health = 85,
            MaxHealth = 100
        }, "shelteredapi");
    }
}
```

Attribute storage for mods:

```csharp
using ModAPI.Actors;

public static class Example
{
    public static void SetAttributes(IActorSystem actors, IActorRecord actor)
    {
        var attrs = new ActorAttributeSetComponent();
        attrs.SetValue("mymod.reputation", 42f, "mymod");
        attrs.SetValue("mymod.courage", 8f, "mymod");

        actors.Set(actor.Id, attrs, "mymod");
    }
}
```

## 5. Custom components

Define a namespaced component:

```csharp
using System;
using ModAPI.Actors;

[Serializable]
public class PersonalityComponent : IActorComponent
{
    public string Disposition;
    public int Loyalty;

    public string ComponentId { get { return "mymod.personality"; } }
    public int Version { get { return 1; } }
    public ActorConflictPolicy ConflictPolicy { get { return ActorConflictPolicy.Replace; } }
}
```

Register a serializer once:

```csharp
using ModAPI.Actors;

public static class Example
{
    public sealed class PersonalityComponent : IActorComponent
    {
        public string Disposition;
        public int Loyalty;
        public string ComponentId { get { return "mymod.personality"; } }
        public int Version { get { return 1; } }
        public ActorConflictPolicy ConflictPolicy { get { return ActorConflictPolicy.Replace; } }
    }

    public static void Register(IActorSystem actors)
    {
        actors.RegisterSerializer(
            new ActorJsonComponentSerializer<PersonalityComponent>("mymod.personality", 1));
    }
}
```

Attach/query/remove:

```csharp
using ModAPI.Actors;

public static class Example
{
    public static void Update<T>(IActorSystem actors, ActorId actorId, T component) where T : class, IActorComponent
    {
        actors.Set(actorId, component, "mymod");
        T stored;
        if (actors.TryGet(actorId, out stored))
        {
            actors.Remove(actorId, stored.ComponentId, "mymod");
        }
    }
}
```

## 6. Queries

```csharp
using ModAPI.Actors;

public static class Example
{
    public static void FindCitizens(IActorSystem actors)
    {
        var persistentCitizens = actors.Enumerate(
            actors.Query()
                .ByKind(ActorKind.Citizen)
                .OnlyPersistent()
                .WithComponent("mymod.personality")
                .Build());
    }
}
```

## 7. Bindings

Bindings let a mod declare stable external identity for an actor without forcing
other mods to know that mod's concrete runtime types.

```csharp
using ModAPI.Actors;

public static class Example
{
    public static void BindFaction(IActorSystem actors)
    {
        var actor = actors.Ensure(new ActorCreateRequest
        {
            Kind = ActorKind.Faction,
            Domain = "factionoverhaul",
            Flags = ActorFlags.Persistent | ActorFlags.Synthetic,
            LifecycleState = ActorLifecycleState.Active,
            PresenceState = ActorPresenceState.Offscreen
        });

        actors.Bind(actor.Id, new ActorBinding
        {
            BindingType = "factionoverhaul.faction",
            BindingKey = "12",
            SourceModId = "factionoverhaul",
            Persistent = true
        }, true);
    }
}
```

Other systems can resolve that actor later:

```csharp
using ModAPI.Actors;

public static class Example
{
    public static bool TryFindFaction(IActorSystem actors, out ActorId actorId)
    {
        return actors.TryResolve("factionoverhaul.faction", "12", out actorId);
    }
}
```

## 8. Adapters

Adapters are modular sync/reconciliation units. A large mod can register many of
them, one per subsystem, without pushing its internal storage model into the
actor registry. Register an adapter through `IActorAdapterRegistry.RegisterAdapter` during plugin initialization.

```csharp
using ModAPI.Actors;

public sealed class FactionRosterAdapter : IActorAdapter
{
    public string AdapterId { get { return "factionoverhaul.roster"; } }
    public int Priority { get { return 100; } }

    public void Synchronize(IActorSystem actors, long currentTick)
    {
    }
}
```

## 9. Simulation

```csharp
using ModAPI.Actors;

public class LoyaltyDecaySystem : IActorSimulationSystem
{
    public string SystemId { get { return "mymod.loyalty_decay"; } }
    public int Priority { get { return 100; } }

    public void Tick(ActorSimulationContext context, int tickStep)
    {
        var actors = context.Registry.Enumerate(
            new ActorQueryBuilder()
                .ByKind(ActorKind.Citizen)
                .WithComponent("mymod.personality")
                .Build());
    }
}
```

Register the system with `IActorSimulationScheduler.RegisterSystem`. The shared actor scheduler runs registered systems. Calling `IActorSimulationScheduler.Tick` advances the shared clock and runs every registered system, including other mods' systems. Call it only from code that owns the whole actor lifecycle, such as an isolated test.

## 10. Events and persistence

```csharp
using ModAPI.Actors;
using System;

public static class Example
{
    public static IDisposable Subscribe(IActorSystem actors, Action onComponentAdded)
    {
        return actors.Subscribe(evt =>
        {
            if (evt.EventType == ActorEventType.ComponentAdded)
                onComponentAdded();
        });
    }
}
```

Dispose the returned subscription when the plugin stops.

- Persistent actors/components are saved through the actor save envelope.
- Persistent bindings are saved with the actor entry and restored on load.
- Unknown component payloads are preserved until a serializer is available.
- Component ids must be namespaced like `modid.component_name`.

## 11. Sheltered characters

`ModAPI.Actors` is the neutral registry/component/event/simulation layer. Use
`ShelteredAPI.Characters.ShelteredCharacters` when the API needs actual
Sheltered character data.

```csharp
using ShelteredAPI.Characters;
using ShelteredAPI.Characters.Abstractions;
using ShelteredAPI.Characters.Models;

public static class Example
{
    public static void FindAndCreate()
    {
        ICharacterProxy firstShelterMember = ShelteredCharacters.Query()
            .FromSource(CharacterSource.RealFamily)
            .InState(CharacterState.InShelter)
            .FirstOrDefault();

        ICharacterProxy persistentNpc = ShelteredCharacters.CreateSyntheticCharacter(
            "Mara",
            "Vale",
            "mymod.mara",
            "mymod");
    }
}
```

The stable character API consists of `ICharacterProxy`, `ICharacterData`,
`ICharacterEffects`, `ICharacterAttributes`, `AttributeModifier`, and
`EffectInstance`. The implementation service and save DTOs are internal.

Raw Sheltered runtime types are available only through explicit escape hatches:

```csharp
using ShelteredAPI.Characters;
using ShelteredAPI.Characters.Abstractions;

public static class Example
{
    public static void Swap(FamilyMember member, EncounterCharacter encounterCharacter)
    {
        ICharacterProxy proxy = ShelteredCharacters.FromFamilyMember(member);
        FamilyMember original = ShelteredCharacters.FindFamilyMember(proxy);

        ShelteredCharacters.SwapEncounterCharacter(encounterCharacter, proxy);
    }
}
```

Prefer actor ids, proxies, and DTOs for normal mod logic. Use the raw
`FamilyMember`, `NpcVisitor`, or `EncounterCharacter` escape hatches only when a
mod is intentionally integrating with Sheltered runtime objects.

See [Shared mod hooks](Shared_Mod_Hooks_Guide.md) for composable speed, body access, panel events, death, timed wear, expedition ticks and map sizes, and [per-mod migration](Shared_Mod_Hooks_Migration.md).
