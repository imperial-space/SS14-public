using Content.Server.Imperial.Fugitives;
using Content.Server.Imperial.Lavaland.Megafauna;
using Content.Shared.Administration.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Events;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.Icemoon;

/// <summary>mining_loot/megafauna/demonic_frost_miner.dm: кристалл воскрешения.</summary>
[RegisterComponent]
public sealed partial class IcemoonResurrectionCrystalComponent : Component
{
    [DataField]
    public EntProtoId Remains = "Ash";
}

/// <summary>Кристалл поглощён: при смерти тело переносится в техтоннели станции и оживает.</summary>
[RegisterComponent]
public sealed partial class IcemoonResurrectionBoundComponent : Component
{
    [DataField]
    public EntProtoId Remains = "Ash";
}

/// <summary>ice_boots/ice_trail: включённые оставляют за собой лёд на 6 секунд.</summary>
[RegisterComponent]
public sealed partial class IcemoonIceTrailComponent : Component
{
    [DataField]
    public string Tile = "FloorIce";

    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(6);

    public Vector2i? LastTile;
}

/// <summary>jackhammer/demonic: knockback 4 и lifesteal 5.</summary>
[RegisterComponent]
public sealed partial class IcemoonDemonicJackhammerComponent : Component
{
    [DataField]
    public float Knockback = 4f;

    [DataField]
    public float Lifesteal = 5f;

    [DataField]
    public float JackhammerHitBaseThrowSpeed = 8f;
}

/// <summary>frost_miner_prism: гаснет до серого, когда шахтёр погибает.</summary>
[RegisterComponent]
public sealed partial class IcemoonFrostMinerPrismComponent : Component;

public sealed class IcemoonLootSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly ITileDefinitionManager _tileDefs = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly MapSystem _map = default!;
    [Dependency] private readonly ItemToggleSystem _toggle = default!;
    [Dependency] private readonly RejuvenateSystem _rejuvenate = default!;
    [Dependency] private readonly ImperialFugitivesRuleSystem _fugitives = default!;
    [Dependency] private readonly MegafaunaAiSystem _ai = default!;
    [Dependency] private readonly ThrowingSystem _throwing = default!;
    [Dependency] private readonly PointLightSystem _light = default!;
    [Dependency] private readonly IcemoonCurseSystem _curse = default!;

    private readonly List<EntityUid> _pendingResurrect = new();
    private readonly Dictionary<(EntityUid Grid, Vector2i Tile), (TimeSpan At, Tile Original)> _iceTiles = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IcemoonResurrectionCrystalComponent, UseInHandEvent>(OnCrystalUse);
        SubscribeLocalEvent<IcemoonResurrectionBoundComponent, MobStateChangedEvent>(OnBoundDeath);
        SubscribeLocalEvent<IcemoonDemonicJackhammerComponent, MeleeHitEvent>(OnJackhammerHit);
    }

    #region Кристалл воскрешения

    private void OnCrystalUse(Entity<IcemoonResurrectionCrystalComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (!HasComp<HumanoidProfileComponent>(args.User))
        {
            _popup.PopupEntity(Loc.GetString("icemoon-resurrection-crystal-denied"), args.User, args.User);
            return;
        }

        EnsureComp<IcemoonResurrectionBoundComponent>(args.User).Remains = ent.Comp.Remains;
        _popup.PopupEntity(Loc.GetString("icemoon-resurrection-crystal-absorb"), args.User, args.User);
        QueueDel(ent);
    }

    private void OnBoundDeath(Entity<IcemoonResurrectionBoundComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            _pendingResurrect.Add(ent);
    }

    /// <summary>resurrect(): клон рассыпается прахом на месте смерти, а сам владелец оживает в тёмных техтоннелях.</summary>
    private void Resurrect(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<IcemoonResurrectionBoundComponent>(uid, out var bound))
            return;

        if (_fugitives.FindMaintenanceSpawn() is not { } target)
            return;

        _popup.PopupEntity(Loc.GetString("icemoon-resurrection-crystal-dragged", ("user", uid)), uid, PopupType.Large);
        Spawn(bound.Remains, Transform(uid).Coordinates);
        RemComp<IcemoonResurrectionBoundComponent>(uid);

        _transform.SetCoordinates(uid, target);
        _rejuvenate.PerformRejuvenate(uid);
        // set_species(/datum/species/shadow)
        _curse.Curse(uid);
        _popup.PopupEntity(Loc.GetString("icemoon-resurrection-crystal-revived"), uid, uid, PopupType.Large);
    }

    #endregion

    #region Ботинки и отбойный молот

    private void OnJackhammerHit(Entity<IcemoonDemonicJackhammerComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        var origin = _transform.GetMapCoordinates(args.User).Position;
        var healed = false;
        foreach (var hit in args.HitEntities)
        {
            if (!HasComp<MobStateComponent>(hit))
                continue;

            if (!healed)
            {
                _ai.Heal(args.User, ent.Comp.Lifesteal);
                healed = true;
            }

            var dir = _transform.GetMapCoordinates(hit).Position - origin;
            if (dir.LengthSquared() > 0.01f)
                _throwing.TryThrow(hit, dir.Normalized() * ent.Comp.Knockback, ent.Comp.JackhammerHitBaseThrowSpeed, args.User);
        }
    }

    private void UpdateIceTrails()
    {
        var query = EntityQueryEnumerator<IcemoonIceTrailComponent>();
        while (query.MoveNext(out var uid, out var trail))
        {
            if (!_toggle.IsActivated(uid) || !_container.TryGetContainingContainer(uid, out var container))
            {
                trail.LastTile = null;
                continue;
            }

            var xform = Transform(container.Owner);
            if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
                continue;

            var indices = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
            if (trail.LastTile == indices)
                continue;
            trail.LastTile = indices;

            if (!_map.TryGetTileRef(gridUid, grid, indices, out var tileRef) || tileRef.Tile.IsEmpty)
                continue;

            var ice = (ContentTileDefinition) _tileDefs[trail.Tile];
            var key = (gridUid, indices);
            var original = _iceTiles.TryGetValue(key, out var existing) ? existing.Original : tileRef.Tile;

            // TIMER_OVERRIDE: повторный шаг продлевает лёд.
            _iceTiles[key] = (_timing.CurTime + trail.Duration, original);
            if (tileRef.Tile.TypeId != ice.TileId)
                _map.SetTile(gridUid, grid, indices, new Tile(ice.TileId));
        }

        if (_iceTiles.Count == 0)
            return;

        var now = _timing.CurTime;
        foreach (var (key, value) in _iceTiles)
        {
            if (now < value.At)
                continue;

            _iceTiles.Remove(key);
            if (TryComp<MapGridComponent>(key.Grid, out var grid))
                _map.SetTile(key.Grid, grid, key.Tile, value.Original);
        }
    }

    #endregion

    /// <summary>loot = plasma remains + ice_energy_crystal; призмы гаснут (set_prism_light(COLOR_GRAY, 1)).</summary>
    /// <remarks>Вызывается из IcemoonBossesSystem: подписка на смерть шахтёра там.</remarks>
    public void OnMinerDied(Entity<IcemoonFrostMinerComponent> ent)
    {
        foreach (var loot in ent.Comp.GuaranteedLoot)
            Spawn(loot, Transform(ent).Coordinates);

        var prisms = EntityQueryEnumerator<IcemoonFrostMinerPrismComponent, PointLightComponent>();
        while (prisms.MoveNext(out var prism, out _, out var light))
        {
            _light.SetColor(prism, Color.Gray, light);
            _light.SetEnergy(prism, 1f, light);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_pendingResurrect.Count > 0)
        {
            foreach (var uid in _pendingResurrect.ToArray())
                Resurrect(uid);
            _pendingResurrect.Clear();
        }

        UpdateIceTrails();
    }
}
