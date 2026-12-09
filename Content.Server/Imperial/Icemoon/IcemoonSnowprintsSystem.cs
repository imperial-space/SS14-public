using System.Linq;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.Icemoon;

/// <summary>TRAIT_NO_SNOWPRINTS: в этой обуви следов на снегу не остаётся (ледоходные ботинки).</summary>
[RegisterComponent]
public sealed partial class IcemoonNoSnowprintsComponent : Component;

/// <summary>Отпечаток на снегу.</summary>
[RegisterComponent]
public sealed partial class IcemoonSnowprintComponent : Component
{
    public TimeSpan ExpireAt;
}

/// <summary>
/// asteroid/snow/add_footprint: люди оставляют следы на снегу Ледяной луны.
/// Во время метели следы не появляются, а с её началом заметаются (snow_clear_footprints).
/// </summary>
public sealed class IcemoonSnowprintsSystem : EntitySystem
{
    private const string SnowTile = "FloorSnow";
    // Imperial: каждый след — сетевая сущность; при сотне игроков на снегу держим их немного и недолго,
    // при переполнении новые следы вытесняют самые старые (а не перестают появляться).
    private const int MaxPrints = 700;
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan ExpireCheck = TimeSpan.FromSeconds(2);
    private readonly Queue<((EntityUid Grid, Vector2i Tile) Key, EntityUid Print)> _order = new();
    private TimeSpan _nextExpire;

    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly ITileDefinitionManager _tileDefs = default!;
    [Dependency] private readonly MapSystem _map = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;

    private readonly Dictionary<EntityUid, (EntityUid Grid, Vector2i Tile)> _lastTile = new();
    private readonly Dictionary<(EntityUid Grid, Vector2i Tile), EntityUid> _prints = new();
    private TimeSpan _nextUpdate;

    private static readonly EntProtoId ImperialSnowprint = "ImperialSnowprint";

    private static readonly TimeSpan UpdateDelay = TimeSpan.FromSeconds(0.2);

    /// <summary>Метель замела все следы на карте.</summary>
    public void ClearMap(EntityUid map)
    {
        foreach (var (key, print) in _prints)
        {
            if (Transform(print).MapUid != map)
                continue;
            QueueDel(print);
            _prints.Remove(key);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextUpdate)
            return;
        _nextUpdate = now + UpdateDelay;

        var walkers = EntityQueryEnumerator<Content.Shared.Mobs.Components.MobStateComponent, TransformComponent>();
        while (walkers.MoveNext(out var uid, out _, out var xform))
        {
            // Следы на Ледяной луне оставляют только люди.
            if (xform.MapUid is not { } map || !HasComp<IcemoonMapComponent>(map))
                continue;
            if (!HasComp<HumanoidProfileComponent>(uid))
                continue;
            if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
                continue;

            var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
            if (_lastTile.TryGetValue(uid, out var last) && last == (gridUid, tile))
                continue;
            _lastTile[uid] = (gridUid, tile);

            if (TryComp<IcemoonSnowstormComponent>(map, out var storm) && storm.State == IcemoonSnowstormState.Active)
                continue;
            if (xform.ParentUid != gridUid)
                continue; // верхом или в чём-то
            if (_inventory.TryGetSlotEntity(uid, "shoes", out var shoes) && HasComp<IcemoonNoSnowprintsComponent>(shoes))
                continue;
            if (!_map.TryGetTileRef(gridUid, grid, tile, out var tileRef) || _tileDefs[tileRef.Tile.TypeId].ID != SnowTile)
                continue;
            if (_prints.TryGetValue((gridUid, tile), out var existing) && !TerminatingOrDeleted(existing))
            {
                _transform.SetLocalRotation(existing, xform.LocalRotation);
                Comp<IcemoonSnowprintComponent>(existing).ExpireAt = now + Lifetime;
                continue;
            }

            while (_prints.Count >= MaxPrints && _order.TryDequeue(out var oldest))
            {
                if (_prints.TryGetValue(oldest.Key, out var p) && p == oldest.Print)
                {
                    _prints.Remove(oldest.Key);
                    QueueDel(p);
                }
            }

            var print = Spawn(ImperialSnowprint, _map.GridTileToLocal(gridUid, grid, tile));
            _transform.SetLocalRotation(print, xform.LocalRotation);
            Comp<IcemoonSnowprintComponent>(print).ExpireAt = now + Lifetime;
            _prints[(gridUid, tile)] = print;
            _order.Enqueue(((gridUid, tile), print));
        }

        if (now < _nextExpire)
            return;
        _nextExpire = now + ExpireCheck;
        // Очередь без мёртвых записей (их вытеснили или замела метель).
        if (_order.Count > MaxPrints * 2)
        {
            var alive = _order.Where(o => _prints.TryGetValue(o.Key, out var p) && p == o.Print).ToList();
            _order.Clear();
            foreach (var o in alive)
                _order.Enqueue(o);
        }

        foreach (var (key, print) in _prints)
        {
            if (TerminatingOrDeleted(print))
            {
                _prints.Remove(key);
                continue;
            }
            if (now >= Comp<IcemoonSnowprintComponent>(print).ExpireAt)
            {
                QueueDel(print);
                _prints.Remove(key);
            }
        }

        // Ушедшие с карты больше не нужны в кэше.
        foreach (var uid in _lastTile.Keys)
        {
            if (TerminatingOrDeleted(uid))
                _lastTile.Remove(uid);
        }
    }
}
