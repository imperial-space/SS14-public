using System.Linq;
using Content.Server.Decals;
using Content.Server.Fluids.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.Light.Components;
using Content.Server.Light.EntitySystems;
using Content.Server.NPC.HTN;
using Content.Server.Power.Components;
using Content.Server.Spawners.Components;
using Content.Server.Spawners.EntitySystems;
using Content.Server.Storage.Components;
using Content.Server.VendingMachines;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Decals;
using Content.Shared.EntityTable;
using Content.Shared.GameTicking.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Silicons.Bots;
using Content.Shared.Tag;
using Content.Shared.Placeable;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Imperial.StationTraits.Traits;

/// <summary>blackout: overload_lighting у 30% щитков станции (в BandaStation вместо 60%).</summary>
[RegisterComponent]
public sealed partial class ImperialTraitBlackoutComponent : Component
{
    [DataField]
    public float Chance = 0.3f;
}

/// <summary>glowsticks: на 11,5% клеток техтоннелей — зажжённые палочки, горят 10–45 минут.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitGlowsticksComponent : Component
{
    [DataField]
    public List<EntProtoId> Sticks = new();

    [DataField]
    public float Density = 0.115f;

    [DataField]
    public TimeSpan MinGlow = TimeSpan.FromMinutes(10);

    [DataField]
    public TimeSpan MaxGlow = TimeSpan.FromMinutes(45);
}

/// <summary>filled_maint / empty_maint: лута в техтоннелях в 1.5 раза больше или вдвое меньше.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitMaintLootComponent : Component
{
    [DataField]
    public float Multiplier = 1f;

    /// <summary>Спавнеры лута техтоннелей.</summary>
    [DataField]
    public List<EntProtoId> Spawners = new();
}

/// <summary>spider_infestation: половина мышей при загрузке станции оказывается пауками.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitSpiderInfestationComponent : Component
{
    [DataField]
    public List<EntProtoId> MouseSpawners = new() { "SpawnMobMouse" };

    [DataField]
    public EntProtoId Spider = "ImperialMobDuctSpider";

    /// <summary>PROB_SPIDER_REPLACEMENT.</summary>
    [DataField]
    public float Chance = 0.5f;
}

/// <summary>medbot_mania: медботы станции лечат все виды урона, половина — «доктора наук».</summary>
[RegisterComponent]
public sealed partial class ImperialTraitMedbotManiaComponent : Component
{
    [DataField]
    public string Reagent = "Omnizine";
}

/// <summary>revenge_of_pun_pun: Пун Пун озверел, вооружился и устроил резню в своей комнате.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitPunPunComponent : Component
{
    [DataField]
    public EntProtoId Monkey = "MobMonkeyPunpun";

    [DataField]
    public Dictionary<EntProtoId, float> Weapons = new();

    [DataField]
    public string HostileFaction = "SimpleHostile";

    [DataField]
    public string HostileRoot = "SimpleHostileCompound";

    [DataField]
    public float ArmPunAmount = 5f;

    [DataField]
    public float ArmPunChance = 0.8f;

    [DataField]
    public float ArmPunAmount2 = 3f;
}

/// <summary>ian_adventure: Иан исчезает в дыму и появляется где-то на станции; две запасные жизни.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitIanAdventureComponent : Component
{
    [DataField]
    public List<EntProtoId> Dogs = new() { "MobCorgiIan" };

    [DataField]
    public int Lives = 2;

    [DataField]
    public EntProtoId Smoke = "ImperialTraitPoofSmoke";
}

/// <summary>Иан с запасными жизнями (multiple_lives).</summary>
[RegisterComponent]
public sealed partial class ImperialTraitIanLivesComponent : Component
{
    [ViewVariables]
    public int Lives;

    [ViewVariables]
    public EntityUid Trait;
}

/// <summary>linked_closets: около 4% шкафов связаны блюспейсом по 2–3.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitLinkedClosetsComponent : Component
{
    [DataField]
    public float MinShare = 0.04f;

    [DataField]
    public float MaxShare = 0.043f;
}

/// <summary>revolutionary_trashing: отсеки командования разгромлены после подавленной революции.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitRevolutionaryTrashingComponent : Component
{
    [DataField]
    public List<string> Graffiti = new();

    [DataField]
    public List<EntProtoId> Spared = new() { "ComputerComms" };

    [DataField]
    public float TrashChance = 0.25f;

    [DataField]
    public float TrashThingChance = 0.4f;

    [DataField]
    public float TrashThingChance2 = 0.15f;

    [DataField]
    public float TrashThingAmount = 100f;

    [DataField]
    public float TrashThingChance3 = 0.6f;

    [DataField]
    public float TrashThingAmount2 = 150f;

    [DataField]
    public float TrashThingAmount3 = 160f;
}

public sealed class ImperialMapTraitsSystem : EntitySystem
{
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly PoweredLightSystem _lights = default!;
    [Dependency] private readonly ExpendableLightSystem _glow = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly DecalSystem _decals = default!;
    [Dependency] private readonly PuddleSystem _puddles = default!;
    [Dependency] private readonly NpcFactionSystem _factions = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly MetaDataSystem _meta = default!;

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";

    private bool _extraLoot;

    private const float MedibotChance = 0.5f;

    public override void Initialize()
    {
        base.Initialize();
        // Лут и мыши решаются при загрузке карты: особенности уже добавлены в лобби, но ещё не начались.
        // MapInit спавнеров занят ванилью, поэтому правим их раньше — при инициализации сущности.
        EntityManager.EntityInitialized += OnEntityInitialized;
        SubscribeLocalEvent<MedibotComponent, MapInitEvent>(OnMedibot);
        SubscribeLocalEvent<ImperialTraitIanLivesComponent, MobStateChangedEvent>(OnIanDied);

        SubscribeLocalEvent<ImperialTraitBlackoutComponent, GameRuleStartedEvent>((u, c, a) => Blackout(c));
        SubscribeLocalEvent<ImperialTraitGlowsticksComponent, GameRuleStartedEvent>((u, c, a) => Glowsticks(c));
        SubscribeLocalEvent<ImperialTraitPunPunComponent, GameRuleStartedEvent>((u, c, a) => ArmPunPun(c));
        SubscribeLocalEvent<ImperialTraitIanAdventureComponent, GameRuleStartedEvent>((u, c, a) => IanAdventure(u, c));
        SubscribeLocalEvent<ImperialTraitLinkedClosetsComponent, GameRuleStartedEvent>((u, c, a) => LinkClosets(c));
        SubscribeLocalEvent<ImperialTraitRevolutionaryTrashingComponent, GameRuleStartedEvent>((u, c, a) => Trash(c));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        EntityManager.EntityInitialized -= OnEntityInitialized;
    }

    private void OnEntityInitialized(Entity<MetaDataComponent> ent)
    {
        if (ent.Comp.EntityPrototype == null)
            return;
        if (TryComp<EntityTableSpawnerComponent>(ent, out var table))
            OnTableSpawner((ent, table));
        else if (TryComp<ConditionalSpawnerComponent>(ent, out var conditional))
            OnConditionalSpawner((ent, conditional));
    }

    private IEnumerable<T> Added<T>() where T : Component
    {
        return _ticker.GetAddedGameRules<T>().Select(r => r.Comp);
    }

    // ───────────── Загрузка карты ─────────────

    private void OnTableSpawner(Entity<EntityTableSpawnerComponent> ent)
    {
        foreach (var trait in Added<ImperialTraitMaintLootComponent>())
        {
            if (MetaData(ent).EntityPrototype is not { } proto || !trait.Spawners.Contains(proto.ID))
                continue;
            // get_effective_lootcount: ×1.5 — каждый второй спавнер даёт ещё один предмет; ×0.5 — каждый второй пуст.
            if (trait.Multiplier > 1f && !_extraLoot && _random.Prob(trait.Multiplier - 1f))
            {
                // Лишний спавнер сам не удваивается.
                _extraLoot = true;
                Spawn(proto.ID, Transform(ent).Coordinates);
                _extraLoot = false;
            }
            else if (trait.Multiplier < 1f && !_random.Prob(trait.Multiplier))
                RemComp<EntityTableSpawnerComponent>(ent);
        }
    }

    private void OnConditionalSpawner(Entity<ConditionalSpawnerComponent> ent)
    {
        foreach (var trait in Added<ImperialTraitSpiderInfestationComponent>())
        {
            if (MetaData(ent).EntityPrototype is { } proto && trait.MouseSpawners.Contains(proto.ID) && _random.Prob(trait.Chance))
                ent.Comp.Prototypes = new List<EntProtoId> { trait.Spider };
        }
    }

    private void OnMedibot(Entity<MedibotComponent> ent, ref MapInitEvent args)
    {
        foreach (var trait in Added<ImperialTraitMedbotManiaComponent>())
        {
            if (!_places.OnStation(ent))
                continue;
            // HEAL_ALL_DAMAGE: каждое лечение — средство от всех видов урона.
            foreach (var treatment in ent.Comp.Treatments.Values)
                treatment.Reagent = trait.Reagent;
            if (_random.Prob(MedibotChance))
                _meta.SetEntityName(ent, Loc.GetString("imperial-trait-medbot-phd", ("name", Name(ent))));
        }
    }

    // ───────────── Начало смены ─────────────

    private void Blackout(ImperialTraitBlackoutComponent trait)
    {
        var byApc = new Dictionary<EntityUid, List<EntityUid>>();
        var lights = EntityQueryEnumerator<PoweredLightComponent, ApcPowerReceiverComponent>();
        while (lights.MoveNext(out var light, out _, out var receiver))
        {
            if (receiver.Provider is not { } provider || !_places.OnStation(light))
                continue;
            if (!byApc.TryGetValue(provider.Owner, out var list))
                byApc[provider.Owner] = list = new List<EntityUid>();
            list.Add(light);
        }
        foreach (var (_, list) in byApc)
        {
            if (!_random.Prob(trait.Chance))
                continue;
            foreach (var light in list)
                _lights.TryDestroyBulb(light);
        }
    }

    private void Glowsticks(ImperialTraitGlowsticksComponent trait)
    {
        if (trait.Sticks.Count == 0)
            return;
        foreach (var gridUid in _places.StationGrids())
        {
            var grid = (gridUid, Comp<MapGridComponent>(gridUid));
            foreach (var room in _places.Rooms(gridUid).Where(r => r.Maintenance))
            {
                var tiles = room.Tiles.ToList();
                _random.Shuffle(tiles);
                foreach (var tile in tiles.Take((int) Math.Round(tiles.Count * trait.Density)))
                {
                    if (!_places.IsFree(grid, tile))
                        continue;
                    var stick = Spawn(_random.Pick(trait.Sticks), _map.GridTileToLocal(gridUid, grid.Item2, tile).Offset(_random.NextVector2(0.3f)));
                    if (!TryComp<ExpendableLightComponent>(stick, out var light))
                        continue;
                    light.GlowDuration = TimeSpan.FromSeconds(_random.NextDouble(trait.MinGlow.TotalSeconds, trait.MaxGlow.TotalSeconds));
                    _glow.TryActivate((stick, light));
                }
            }
        }
    }

    private void ArmPunPun(ImperialTraitPunPunComponent trait)
    {
        var query = EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var monkey, out var meta))
        {
            if (meta.EntityPrototype?.ID != trait.Monkey.Id)
                continue;
            if (trait.Weapons.Count > 0)
            {
                var weapon = Spawn(Weighted(trait.Weapons), Transform(monkey).Coordinates);
                if (!_hands.TryPickupAnyHand(monkey, weapon, checkActionBlocker: false))
                    QueueDel(weapon);
            }
            // ai_controller/monkey/angry: враждебен ко всем.
            _factions.ClearFactions(monkey);
            _factions.AddFaction(monkey, trait.HostileFaction);
            if (TryComp<HTNComponent>(monkey, out var htn))
            {
                htn.RootTask = new HTNCompoundTask { Task = trait.HostileRoot };
                EntityManager.System<HTNSystem>().Replan(htn);
            }

            // Кровавый след по комнате и лужи вокруг.
            if (_places.RoomOf(monkey) is not { } room)
                continue;
            var grid = Comp<MapGridComponent>(room.Grid);
            var free = room.Tiles.Where(t => _places.IsFree((room.Grid, grid), t)).ToList();
            if (free.Count == 0)
                continue;
            _xform.SetCoordinates(monkey, _map.GridTileToLocal(room.Grid, grid, _random.Pick(free)));
            for (var i = _random.Next(10, 41); i > 0; i--)
                Bleed(_map.GridTileToLocal(room.Grid, grid, _random.Pick(free)), trait.ArmPunAmount);
            var path = free.OrderBy(t => (t - free[0]).Length).Take(30).ToList();
            foreach (var step in path)
            {
                if (_random.Prob(trait.ArmPunChance))
                    Bleed(_map.GridTileToLocal(room.Grid, grid, step), trait.ArmPunAmount2);
            }
        }
    }

    private void Bleed(EntityCoordinates coords, float amount)
    {
        _puddles.TrySpillAt(coords, new Solution("Blood", amount), out _, sound: false);
    }

    private void IanAdventure(EntityUid trait, ImperialTraitIanAdventureComponent comp)
    {
        var query = EntityQueryEnumerator<MetaDataComponent>();
        var dogs = new List<EntityUid>();
        while (query.MoveNext(out var dog, out var meta))
        {
            if (meta.EntityPrototype is { } proto && comp.Dogs.Contains(proto.ID))
                dogs.Add(dog);
        }
        foreach (var dog in dogs)
        {
            var lives = EnsureComp<ImperialTraitIanLivesComponent>(dog);
            lives.Lives = comp.Lives;
            lives.Trait = trait;
            Poof(dog, comp.Smoke);
        }
    }

    /// <summary>do_smoke и прыжок в безопасное место станции.</summary>
    private void Poof(EntityUid dog, EntProtoId smoke)
    {
        if (_places.RandomFreeTile() is not { } target)
            return;
        Spawn(smoke, Transform(dog).Coordinates);
        _xform.SetCoordinates(dog, target);
        Spawn(smoke, target);
    }

    /// <summary>multiple_lives: новый Иан появляется где-то ещё, старое тело исчезает.</summary>
    private void OnIanDied(Entity<ImperialTraitIanLivesComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || ent.Comp.Lives <= 0 ||
            !TryComp<ImperialTraitIanAdventureComponent>(ent.Comp.Trait, out var comp) ||
            MetaData(ent).EntityPrototype is not { } proto)
            return;
        var dog = Spawn(proto.ID, Transform(ent).Coordinates);
        _meta.SetEntityName(dog, Name(ent));
        var lives = EnsureComp<ImperialTraitIanLivesComponent>(dog);
        lives.Lives = ent.Comp.Lives - 1;
        lives.Trait = ent.Comp.Trait;
        Poof(dog, comp.Smoke);
        Spawn(comp.Smoke, Transform(ent).Coordinates);
        QueueDel(ent);
    }

    private void LinkClosets(ImperialTraitLinkedClosetsComponent trait)
    {
        var closets = new List<EntityUid>();
        var query = EntityQueryEnumerator<Content.Shared.Storage.Components.EntityStorageComponent, MetaDataComponent>();
        while (query.MoveNext(out var ent, out _, out var meta))
        {
            if (HasComp<Content.Shared.Item.ItemComponent>(ent) || meta.EntityPrototype is not { } proto ||
                !(proto.ID.Contains("Locker") || proto.ID.Contains("Closet")) || !_places.OnStation(ent))
                continue;
            closets.Add(ent);
        }
        var links = (int) Math.Round(closets.Count * _random.NextFloat(trait.MinShare, trait.MaxShare));
        for (var i = 0; i < links; i++)
        {
            var group = new List<EntityUid>();
            for (var n = _random.Next(2, 4); n > 0 && closets.Count > 0; n--)
                group.Add(_random.PickAndTake(closets));
            if (group.Count < 2)
                break;
            // Ванильный блюспейс-шкаф: закрытое в одном уходит в связанный.
            foreach (var closet in group)
            {
                var locker = EnsureComp<BluespaceLockerComponent>(closet);
                foreach (var other in group)
                {
                    if (other != closet)
                        locker.BluespaceLinks.Add(other);
                }
            }
        }
    }

    /// <summary>trash_this_place: граффити, разбитые лампы, окна, столы, стулья, компьютеры и автоматы командования.</summary>
    private void Trash(ImperialTraitRevolutionaryTrashingComponent trait)
    {
        var graffiti = trait.Graffiti.Where(g => _proto.HasIndex<DecalPrototype>(g)).ToList();
        foreach (var gridUid in _places.StationGrids())
        {
            var grid = Comp<MapGridComponent>(gridUid);
            foreach (var room in _places.Rooms(gridUid).Where(r => r.Command))
            {
                foreach (var tile in room.Tiles)
                {
                    if (graffiti.Count > 0 && _random.Prob(trait.TrashChance))
                    {
                        var coords = _map.GridTileToLocal(gridUid, grid, tile).Offset(_random.NextVector2(0.3f)).Offset(new System.Numerics.Vector2(-0.5f, -0.5f));
                        _decals.TryAddDecal(_random.Pick(graffiti), coords, out _, new Color(_random.NextFloat(), _random.NextFloat(), _random.NextFloat()), cleanable: true);
                    }
                    foreach (var thing in _map.GetAnchoredEntities(gridUid, grid, tile).ToList())
                        TrashThing(thing, trait);
                }
            }
        }
    }

    private void TrashThing(EntityUid thing, ImperialTraitRevolutionaryTrashingComponent trait)
    {
        var id = MetaData(thing).EntityPrototype?.ID ?? string.Empty;
        if (trait.Spared.Contains(id))
            return;
        if (HasComp<PoweredLightComponent>(thing))
        {
            if (_random.Prob(trait.TrashThingChance))
                _lights.TryDestroyBulb(thing);
        }
        else if (_tag.HasTag(thing, WindowTag))
        {
            if (_random.Prob(trait.TrashThingChance2))
                Hit(thing, _random.Next(30, 91));
        }
        else if (HasComp<PlaceableSurfaceComponent>(thing) && id.Contains("Table"))
        {
            if (_random.Prob(trait.TrashThingChance))
                Hit(thing, trait.TrashThingAmount);
        }
        else if (HasComp<StrapComponent>(thing) && id.Contains("Chair"))
        {
            if (_random.Prob(trait.TrashThingChance3))
                Hit(thing, trait.TrashThingAmount2);
        }
        else if (id.StartsWith("Computer"))
        {
            if (_random.Prob(0.3f))
                Hit(thing, trait.TrashThingAmount3);
        }
        else if (HasComp<Content.Shared.VendingMachines.VendingMachineComponent>(thing))
        {
            if (_random.Prob(0.45f) && _random.Prob(0.5f))
                Hit(thing, trait.TrashThingAmount2);
        }
        else if (id.Contains("FireAxeCabinet"))
        {
            Hit(thing, 90);
        }
    }

    private void Hit(EntityUid uid, float amount)
    {
        _damage.TryChangeDamage(uid, new DamageSpecifier(_proto.Index(Blunt), amount), ignoreResistances: true);
    }

    private T Weighted<T>(Dictionary<T, float> options) where T : notnull
    {
        var roll = _random.NextFloat(options.Values.Sum());
        foreach (var (key, weight) in options)
        {
            roll -= weight;
            if (roll <= 0)
                return key;
        }
        return options.Keys.Last();
    }
}
