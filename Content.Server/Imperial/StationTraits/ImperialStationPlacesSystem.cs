using System.Linq;
using System.Numerics;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared.Access.Components;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Pinpointer;
using Content.Shared.Station.Components;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Imperial.StationTraits;

/// <summary>
/// Области станции TG для особенностей: в SS14 их нет, поэтому комнаты находятся заливкой пола до стен, окон и дверей.
/// Комната — техтоннели, если большая часть её дверей пускает по доступу «Техтоннели», командование — по доступу
/// командования. Имя места — ближайший маяк навкарты.
/// </summary>
public sealed class ImperialStationPlacesSystem : EntitySystem
{
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly TurfSystem _turf = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly HashSet<string> MaintAccess = new() { "Maintenance" };
    private static readonly HashSet<string> CommandAccess = new() { "Command", "Captain", "HeadOfPersonnel" };

    /// <summary>Комнаты больше этого — коридоры, а не отсеки.</summary>
    private const int MaxRoom = 1500;

    private readonly Dictionary<EntityUid, List<ImperialStationRoom>> _rooms = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _rooms.Clear());
    }

    /// <summary>GLOB.the_station_areas: сетки станций с должностями (без шаттлов прибытия и обломков).</summary>
    public List<EntityUid> StationGrids()
    {
        var grids = new List<EntityUid>();
        var stations = EntityQueryEnumerator<StationJobsComponent, StationDataComponent>();
        while (stations.MoveNext(out var station, out _, out var data))
        {
            if (_station.GetLargestGrid((station, data)) is { } grid)
                grids.Add(grid);
        }
        return grids;
    }

    /// <summary>Станция, к которой относится сетка, или null.</summary>
    public bool OnStation(EntityUid uid)
    {
        return Transform(uid).GridUid is { } grid && StationGrids().Contains(grid);
    }

    /// <summary>Клетка — пол без стены, окна, двери и твёрдой непроходимой мебели.</summary>
    public bool IsFree(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) || tileRef.Tile.IsEmpty || _turf.IsSpace(tileRef))
            return false;
        foreach (var ent in _map.GetAnchoredEntities(grid, grid.Comp, tile))
        {
            if (TryComp<PhysicsComponent>(ent, out var body) && body.CanCollide && body.Hard &&
                (body.CollisionLayer & (int) CollisionGroup.Impassable) != 0)
                return false;
        }
        return true;
    }

    /// <summary>get_safe_random_station_turf: случайная свободная клетка станции, подходящая под условие.</summary>
    public EntityCoordinates? RandomFreeTile(Func<ImperialStationRoom, bool>? roomFilter = null)
    {
        var rooms = StationGrids().SelectMany(Rooms).Where(r => roomFilter == null || roomFilter(r)).ToList();
        for (var attempt = 0; attempt < 30 && rooms.Count > 0; attempt++)
        {
            var room = _random.Pick(rooms);
            var tile = _random.Pick(room.Tiles);
            var grid = (room.Grid, Comp<MapGridComponent>(room.Grid));
            if (IsFree(grid, tile))
                return _map.GridTileToLocal(room.Grid, grid.Item2, tile);
        }
        return null;
    }

    /// <summary>Комнаты сетки: заливка пола до стен, окон и дверей. Считается один раз за раунд.</summary>
    public List<ImperialStationRoom> Rooms(EntityUid gridUid)
    {
        if (_rooms.TryGetValue(gridUid, out var cached))
            return cached;
        var result = new List<ImperialStationRoom>();
        _rooms[gridUid] = result;
        if (!TryComp<MapGridComponent>(gridUid, out var gridComp))
            return result;
        var grid = (gridUid, gridComp);

        var visited = new HashSet<Vector2i>();
        var tiles = _map.GetAllTilesEnumerator(gridUid, gridComp);
        while (tiles.MoveNext(out var start))
        {
            if (visited.Contains(start.Value.GridIndices) || Blocked(grid, start.Value.GridIndices, out _))
                continue;
            var room = new ImperialStationRoom(gridUid);
            var doors = new HashSet<EntityUid>();
            var queue = new Queue<Vector2i>();
            queue.Enqueue(start.Value.GridIndices);
            visited.Add(start.Value.GridIndices);
            while (queue.TryDequeue(out var pos))
            {
                room.Tiles.Add(pos);
                foreach (var dir in new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) })
                {
                    var next = pos + dir;
                    if (visited.Contains(next))
                        continue;
                    if (Blocked(grid, next, out var door))
                    {
                        if (door is { } d)
                            doors.Add(d);
                        continue;
                    }
                    visited.Add(next);
                    queue.Enqueue(next);
                }
            }
            room.Doors.AddRange(doors);
            Classify(room);
            result.Add(room);
        }
        return result;
    }

    /// <summary>Стена, окно, дверь или космос; дверь возвращается отдельно — по ней узнаётся назначение комнаты.</summary>
    private bool Blocked(Entity<MapGridComponent> grid, Vector2i tile, out EntityUid? door)
    {
        door = null;
        if (!_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) || tileRef.Tile.IsEmpty || _turf.IsSpace(tileRef))
            return true;
        foreach (var ent in _map.GetAnchoredEntities(grid, grid.Comp, tile))
        {
            if (HasComp<DoorComponent>(ent))
            {
                door = ent;
                return true;
            }
            if (_tag.HasTag(ent, WallTag) || _tag.HasTag(ent, WindowTag))
                return true;
        }
        return false;
    }

    private void Classify(ImperialStationRoom room)
    {
        if (room.Doors.Count == 0 || room.Tiles.Count > MaxRoom)
            return;
        var maint = 0;
        var command = 0;
        foreach (var door in room.Doors)
        {
            if (!TryComp<AccessReaderComponent>(door, out var reader))
                continue;
            var access = reader.AccessLists.SelectMany(l => l).Select(a => a.Id).ToHashSet();
            if (access.Overlaps(MaintAccess))
                maint++;
            if (access.Overlaps(CommandAccess))
                command++;
        }
        room.Maintenance = maint * 2 > room.Doors.Count;
        room.Command = command * 2 > room.Doors.Count;
    }

    /// <summary>Комната, в которой стоит сущность.</summary>
    public ImperialStationRoom? RoomOf(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return null;
        var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        return Rooms(gridUid).FirstOrDefault(r => r.Contains(tile));
    }

    /// <summary>get_area_name: подпись ближайшего маяка навкарты.</summary>
    public string? NearestBeacon(EntityUid uid)
    {
        var pos = _xform.GetMapCoordinates(uid);
        string? best = null;
        var bestDist = float.MaxValue;
        var beacons = EntityQueryEnumerator<NavMapBeaconComponent, TransformComponent>();
        while (beacons.MoveNext(out var beacon, out var comp, out var xform))
        {
            if (!comp.Enabled || comp.Text == null || xform.MapID != pos.MapId)
                continue;
            var dist = (_xform.GetWorldPosition(xform) - pos.Position).LengthSquared();
            if (dist >= bestDist)
                continue;
            bestDist = dist;
            best = comp.Text;
        }
        return best;
    }
}

/// <summary>Комната станции: клетки, двери по краю и назначение по доступу дверей.</summary>
public sealed class ImperialStationRoom(EntityUid grid)
{
    public readonly EntityUid Grid = grid;
    public readonly List<Vector2i> Tiles = new();
    public readonly List<EntityUid> Doors = new();
    public bool Maintenance;
    public bool Command;

    private HashSet<Vector2i>? _set;

    public bool Contains(Vector2i tile)
    {
        _set ??= Tiles.ToHashSet();
        return _set.Contains(tile);
    }
}
