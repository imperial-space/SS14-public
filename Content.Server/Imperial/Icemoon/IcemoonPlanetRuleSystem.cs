using System.IO;
using System.Linq;
using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking.Rules;
using Content.Server.Imperial.Lavaland.LavalandShuttle;
using Content.Server.Imperial.ZLevels;
using Content.Server.Parallax;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.GameTicking.Components;
using Content.Shared.Light.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Station.Components;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server.Imperial.Icemoon;

/// <summary>
/// Создаёт Ледяную луну: поверхность (снег, лёд, ели, реки жидкой плазмы) и подземелье (снежные пещеры),
/// связанные Z-уровнями и трапами, холодную атмосферу ICEMOON_DEFAULT_ATMOS, руины, мегафауну и площадку шаттла.
/// </summary>
public sealed class IcemoonPlanetRuleSystem : GameRuleSystem<IcemoonPlanetRuleComponent>
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly ITileDefinitionManager _tiles = default!;
    [Dependency] private readonly AtmosphereSystem _atmos = default!;
    [Dependency] private readonly BiomeSystem _biome = default!;
    [Dependency] private readonly MapLoaderSystem _loader = default!;
    [Dependency] private readonly MetaDataSystem _meta = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;
    [Dependency] private readonly ShuttleSystem _shuttle = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly ZLevelSystem _zlevels = default!;
    [Dependency] private readonly IMapManager _mapManager = default!;
    [Dependency] private readonly Content.Server.Imperial.Bitrunning.BitrunningDomainLoaderSystem _layouts = default!;
    [Dependency] private readonly Content.Server.Decals.DecalSystem _decals = default!;

    private static readonly EntProtoId ImperialIcemoonLiquidPlasma = "ImperialIcemoonLiquidPlasma";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LavalandShuttleConsoleComponent, MapInitEvent>(OnConsoleMapInit);
    }

    /// <summary>Консоль шаттла, появившаяся позже луны (лаваленд стартовал вторым), тоже знает про неё.</summary>
    private void OnConsoleMapInit(Entity<LavalandShuttleConsoleComponent> ent, ref MapInitEvent args)
    {
        var query = EntityQueryEnumerator<IcemoonPlanetRuleComponent>();
        while (query.MoveNext(out var rule))
        {
            if (rule.SurfaceMap is { } surface && !TerminatingOrDeleted(surface))
                ent.Comp.IcemoonMap = surface;
            if (rule.OutpostGrid is { } outpost && !TerminatingOrDeleted(outpost))
                ent.Comp.IcemoonOutpostGrid = outpost;
        }
    }

    protected override void Started(EntityUid uid, IcemoonPlanetRuleComponent comp, GameRuleComponent rule, GameRuleStartedEvent args)
    {
        var floor = new Tile(_tiles[comp.FloorTile].TileId);

        // Черты станции Icebox: «лес» и «вечная метель».
        var forested = _random.Prob(comp.ForestedChance);
        var surfaceMobs = forested && comp.ForestedMobLayers.Count > 0 ? comp.ForestedMobLayers : comp.SurfaceMobLayers;
        var surfaceLight = _random.Prob(comp.BrightDayChance) ? comp.BrightDayLight : comp.SurfaceLight;
        var surface = CreatePlanet(comp, forested ? comp.ForestedBiome : comp.SurfaceBiome, surfaceLight, comp.SurfaceOreLayers, surfaceMobs,
            Loc.GetString("imperial-icemoon-surface-name"), false);
        var caves = CreatePlanet(comp, comp.UndergroundBiome, comp.UndergroundLight, comp.UndergroundOreLayers, comp.UndergroundMobLayers,
            Loc.GetString("imperial-icemoon-underground-name"), true);
        var deep = CreatePlanet(comp, comp.DeepBiome, comp.DeepLight, comp.DeepOreLayers, comp.DeepMobLayers,
            Loc.GetString("imperial-icemoon-deep-name"), true);
        comp.SurfaceMap = surface.Map;
        comp.UndergroundMap = caves.Map;
        comp.DeepMap = deep.Map;

        if (_random.Prob(comp.EndlessStormChance) && TryComp<IcemoonSnowstormComponent>(surface.Map, out var storm))
            storm.Endless = true;

        // Всё, что стоит на планете, загружается до инициализации карты: биом не насыпет скал внутрь руин.
        var surfaceBounds = new List<Box2> { Box2.CenteredAround(Vector2.Zero, new Vector2(comp.LandingRadius * 2)) };
        var cavesBounds = new List<Box2>();
        var deepBounds = new List<Box2>();
        ReserveArea(surface.Map, Box2.CenteredAround(Vector2.Zero, new Vector2(comp.LandingRadius * 2)), floor);

        LoadOutpost(comp, surface.MapId, surfaceBounds);
        LoadRuins(comp, surface.MapId, comp.SurfaceRuins, surfaceBounds);
        LoadRuins(comp, caves.MapId, comp.UndergroundRuins, cavesBounds);

        // always_spawn_with = PLACE_BELOW: шахта на поверхности и её подземная часть ровно одна над другой.
        for (var i = 0; i < Math.Min(comp.PairedSurfaceLayouts.Count, comp.PairedUndergroundLayouts.Count); i++)
        {
            var top = _layouts.GetLayout(new ResPath(comp.PairedSurfaceLayouts[i]));
            var bottom = _layouts.GetLayout(new ResPath(comp.PairedUndergroundLayouts[i]));
            if (top == null || bottom == null)
                continue;
            var size = new Vector2(Math.Max(top.Width, bottom.Width), Math.Max(top.Height, bottom.Height));
            var pos = FindPosition(comp, new Box2(Vector2.Zero, size), surfaceBounds.Concat(cavesBounds).ToList());
            BuildLayoutAt(surface.MapId, comp.PairedSurfaceLayouts[i], top, pos, surfaceBounds);
            BuildLayoutAt(caves.MapId, comp.PairedUndergroundLayouts[i], bottom, pos, cavesBounds);
        }

        BuildLayouts(comp, surface.MapId, comp.RequiredSurfaceLayouts, comp.SurfaceLayouts, comp.SurfaceLayoutCount, surfaceBounds);

        // Подземные руины TG ставятся на оба пещерных уровня: делим пул между ними без повторов.
        var pool = comp.UndergroundLayouts
            .Where(p => !comp.RequiredUndergroundLayouts.Contains(p) && !comp.RequiredDeepLayouts.Contains(p) && !comp.PairedUndergroundLayouts.Contains(p))
            .ToList();
        _random.Shuffle(pool);
        var cavesPool = pool.Take(comp.UndergroundLayoutCount).ToList();
        var deepPool = pool.Skip(comp.UndergroundLayoutCount).Take(comp.DeepLayoutCount).ToList();
        BuildLayouts(comp, caves.MapId, comp.RequiredUndergroundLayouts, cavesPool, cavesPool.Count, cavesBounds);
        BuildLayouts(comp, deep.MapId, comp.RequiredDeepLayouts, deepPool, deepPool.Count, deepBounds);

        // Трапы и провалы: поверхность ↔ верхние пещеры, верхние ↔ глубокие.
        var upperLadders = ReserveLinks(comp, comp.Ladders, 5f, surface.Map, caves.Map, surfaceBounds, cavesBounds, floor);
        var lowerLadders = ReserveLinks(comp, comp.Ladders, 5f, caves.Map, deep.Map, cavesBounds, deepBounds, floor);
        var chasms = ReserveLinks(comp, comp.Chasms, comp.ChasmRadius * 2 + 3f, surface.Map, caves.Map, surfaceBounds, cavesBounds, floor);

        InitializePlanet(surface.Map, surface.MapId);
        ReplaceOutpostLava(comp);
        InitializePlanet(caves.Map, caves.MapId);
        InitializePlanet(deep.Map, deep.MapId);

        // Глубокие пещеры — этаж 0, верхние — 1, поверхность — 2.
        _zlevels.SetLevel(deep.Map, IcemoonPlanetRuleComponent.Stack, 0);
        _zlevels.SetLevel(caves.Map, IcemoonPlanetRuleComponent.Stack, 1);
        _zlevels.SetLevel(surface.Map, IcemoonPlanetRuleComponent.Stack, 2);

        foreach (var pos in upperLadders)
        {
            Spawn(comp.LadderPrototype, new EntityCoordinates(caves.Map, pos + new Vector2(0.5f)));
            Spawn(comp.LadderPrototype, new EntityCoordinates(surface.Map, pos + new Vector2(0.5f)));
        }
        foreach (var pos in lowerLadders)
        {
            Spawn(comp.LadderPrototype, new EntityCoordinates(deep.Map, pos + new Vector2(0.5f)));
            Spawn(comp.LadderPrototype, new EntityCoordinates(caves.Map, pos + new Vector2(0.5f)));
        }

        foreach (var pos in chasms)
            DigChasm(comp, surface.Map, pos);

        foreach (var proto in comp.SurfaceMegafauna)
            SpawnAtFreeTile(comp, surface.Map, proto, surfaceBounds, floor);
        foreach (var proto in comp.UndergroundMegafauna)
            SpawnAtFreeTile(comp, caves.Map, proto, cavesBounds, floor);
        foreach (var proto in comp.DeepMegafauna)
            SpawnAtFreeTile(comp, deep.Map, proto, deepBounds, floor);

        SpawnBorder(comp, surface.Map, floor);
        SpawnBorder(comp, caves.Map, floor);
        SpawnBorder(comp, deep.Map, floor);

        ConnectShuttle(comp, surface.Map);
    }

    /// <summary>Свободные клетки, расчищенные на двух соседних этажах (трапы, провалы).</summary>
    private List<Vector2> ReserveLinks(IcemoonPlanetRuleComponent comp, int count, float size, EntityUid upper, EntityUid lower,
        List<Box2> upperBounds, List<Box2> lowerBounds, Tile floor)
    {
        var result = new List<Vector2>();
        for (var i = 0; i < count; i++)
        {
            var pos = FindFreePosition(comp, upperBounds, lowerBounds);
            var area = Box2.CenteredAround(pos + new Vector2(0.5f), new Vector2(size));
            ReserveArea(upper, area, floor);
            ReserveArea(lower, area, floor);
            upperBounds.Add(area);
            lowerBounds.Add(area);
            result.Add(pos);
        }
        return result;
    }

    private (EntityUid Map, MapId MapId) CreatePlanet(IcemoonPlanetRuleComponent comp, string biomeId, Color light,
        List<string> ores, List<string> mobs, string name, bool underground)
    {
        var mapUid = _maps.CreateMap(out var mapId, runMapInit: false);
        _meta.SetEntityName(mapUid, name);
        EnsureComp<IcemoonMapComponent>(mapUid).Underground = underground;
        if (!underground)
            EnsureComp<IcemoonSnowstormComponent>(mapUid);

        _biome.EnsurePlanet(mapUid, _proto.Index<BiomeTemplatePrototype>(biomeId), _random.Next(), null, light);

        var moles = new float[Atmospherics.AdjustedNumberOfGases];
        moles[(int) Gas.Oxygen] = comp.Oxygen;
        moles[(int) Gas.Nitrogen] = comp.Nitrogen;
        _atmos.SetMapAtmosphere(mapUid, false, new GasMixture(moles, comp.Temperature));

        var biome = Comp<BiomeComponent>(mapUid);
        foreach (var layer in ores)
            _biome.AddMarkerLayer(mapUid, biome, layer);
        foreach (var layer in mobs)
            _biome.AddMarkerLayer(mapUid, biome, layer);

        return (mapUid, mapId);
    }

    /// <summary>Неровное пятно открытого пространства: всё, что на него ступит, упадёт этажом ниже.</summary>
    private void DigChasm(IcemoonPlanetRuleComponent comp, EntityUid map, Vector2 center)
    {
        if (!TryComp<MapGridComponent>(map, out var grid))
            return;

        var open = new Tile(_tiles[comp.ChasmTile].TileId);
        var tiles = new List<(Vector2i, Tile)>();
        var r = (int) MathF.Ceiling(comp.ChasmRadius);
        for (var x = -r; x <= r; x++)
        for (var y = -r; y <= r; y++)
        {
            var jitter = _random.NextFloat(-0.6f, 0.6f);
            if (new Vector2(x, y).Length() > comp.ChasmRadius + jitter)
                continue;
            tiles.Add((new Vector2i((int) center.X + x, (int) center.Y + y), open));
        }

        _maps.SetTiles(map, grid, tiles);
    }

    /// <summary>Аванпост переработки (тот же, что на лаваленде) в центре поверхности, рядом с площадкой.</summary>
    private void LoadOutpost(IcemoonPlanetRuleComponent comp, MapId mapId, List<Box2> placed)
    {
        if (comp.OutpostMap is not { } path)
            return;

        var opts = DeserializationOptions.Default with { InitializeMaps = true };
        if (!_loader.TryLoadGrid(mapId, new ResPath(path), out var gridEnt, opts, new Vector2(5000f, 0f)) || gridEnt == null)
            return;

        var bounds = gridEnt.Value.Comp.LocalAABB;
        var pos = -bounds.Center;
        _xform.SetWorldPosition(gridEnt.Value.Owner, pos);
        placed.Add(bounds.Translated(pos).Enlarged(5f));
        comp.OutpostGrid = gridEnt.Value.Owner;
        comp.PendingAtmosRebuild.Add(gridEnt.Value.Owner);
    }

    /// <summary>Лава аванпоста лаваленда на луне — холодная плазма.</summary>
    private void ReplaceOutpostLava(IcemoonPlanetRuleComponent comp)
    {
        if (comp.OutpostGrid is not { } grid)
            return;

        var lava = new List<EntityUid>();
        var query = EntityQueryEnumerator<Content.Shared.StepTrigger.Components.StepTriggerComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var xform, out var meta))
        {
            if (xform.GridUid == grid && meta.EntityPrototype?.ID == "FloorLavaEntity")
                lava.Add(uid);
        }

        foreach (var uid in lava)
        {
            Spawn(ImperialIcemoonLiquidPlasma, Transform(uid).Coordinates);
            QueueDel(uid);
        }
    }

    /// <summary>Клетки области не получат скал и флоры биома.</summary>
    private void ReserveArea(EntityUid map, Box2 area, Tile floor)
    {
        if (!TryComp<MapGridComponent>(map, out var grid))
            return;
        var tiles = new List<(Vector2i, Tile)>();
        _biome.ReserveTiles(map, area, tiles);
        // Под площадкой всегда ровный снег.
        for (var i = 0; i < tiles.Count; i++)
            tiles[i] = (tiles[i].Item1, floor);
        _maps.SetTiles(map, grid, tiles);
    }

    private void LoadRuins(IcemoonPlanetRuleComponent comp, MapId mapId, List<string> ruins, List<Box2> placed)
    {
        var opts = DeserializationOptions.Default with { InitializeMaps = true };
        foreach (var path in ruins)
        {
            if (!_loader.TryLoadGrid(mapId, new ResPath(path), out var gridEnt, opts, new Vector2(5000f, 0f)) || gridEnt == null)
                continue;

            var bounds = gridEnt.Value.Comp.LocalAABB;
            var pos = FindPosition(comp, bounds, placed);
            _xform.SetWorldPosition(gridEnt.Value.Owner, pos);
            placed.Add(bounds.Translated(pos).Enlarged(5f));
            comp.PendingAtmosRebuild.Add(gridEnt.Value.Owner);
        }
    }

    /// <summary>
    /// Руины TG из раскладок: каждая — свой грид на планете, до инициализации карты (биом не насыпет в них скал).
    /// Воздух общий с планетой: своей атмосферы у грида нет.
    /// </summary>
    private void BuildLayouts(IcemoonPlanetRuleComponent comp, MapId mapId, List<string> required, List<string> pool, int count, List<Box2> placed)
    {
        var chosen = new List<string>(required);
        var rest = pool.Where(p => !required.Contains(p)).ToList();
        _random.Shuffle(rest);
        chosen.AddRange(rest.Take(count));

        foreach (var path in chosen)
        {
            if (_layouts.GetLayout(new ResPath(path)) is not { } layout)
            {
                Log.Warning($"Руина Ледяной луны не найдена: {path}");
                continue;
            }

            var pos = FindPosition(comp, new Box2(0, 0, layout.Width, layout.Height), placed);
            BuildLayoutAt(mapId, path, layout, pos, placed);
        }
    }

    private void BuildLayoutAt(MapId mapId, string path, Content.Server.Imperial.Bitrunning.BitrunningDomainLoaderSystem.DomainLayout layout, Vector2 pos, List<Box2> placed)
    {
        var tileCache = new Dictionary<string, Tile?>();
        placed.Add(new Box2(0, 0, layout.Width, layout.Height).Translated(pos).Enlarged(5f));
        {
            var gridEnt = _mapManager.CreateGridEntity(mapId);
            var grid = gridEnt.Owner;
            _xform.SetWorldPosition(grid, pos);
            _meta.SetEntityName(grid, Path.GetFileNameWithoutExtension(path));

            var tiles = new List<(Vector2i, Tile)>();
            var spawns = new List<(Vector2i Pos, string Proto, float Deg)>();
            for (var row = 0; row < layout.Rows.Count; row++)
            {
                var line = layout.Rows[row];
                var y = layout.Height - 1 - row;
                for (var col = 0; col * layout.KeyLength < line.Length; col++)
                {
                    var key = line.Substring(col * layout.KeyLength, layout.KeyLength);
                    if (!layout.Legend.TryGetValue(key, out var cell))
                        continue;
                    if (!tileCache.TryGetValue(cell.Tile, out var tile))
                    {
                        tile = cell.Tile != "Space" && _tiles.TryGetDefinition(cell.Tile, out var def) ? new Tile(def.TileId) : null;
                        tileCache[cell.Tile] = tile;
                    }
                    if (tile is not { } t)
                        continue;
                    var at = new Vector2i(col, y);
                    tiles.Add((at, t));
                    foreach (var (proto, deg) in cell.Entities)
                        spawns.Add((at, proto, deg));
                }
            }

            _maps.SetTiles(grid, gridEnt.Comp, tiles);
            RemComp<GridAtmosphereComponent>(grid);

            foreach (var (at, proto, deg) in spawns)
            {
                if (proto.StartsWith('#'))
                {
                    _decals.TryAddDecal(proto.Substring(1), new EntityCoordinates(grid, at.X, at.Y), out _, rotation: Angle.FromDegrees(deg), cleanable: false);
                    continue;
                }
                if (!_proto.HasIndex<EntityPrototype>(proto))
                    continue;
                var ent = Spawn(proto, new EntityCoordinates(grid, at.X + 0.5f, at.Y + 0.5f));
                if (deg != 0f)
                    _xform.SetLocalRotation(ent, Angle.FromDegrees(deg));
            }
        }
    }

    private void InitializePlanet(EntityUid map, MapId mapId)
    {
        try
        {
            _maps.InitializeMap(mapId);
        }
        catch (Exception e)
        {
            Log.Error($"Ошибка при инициализации карты Ледяной луны: {e}");
            _maps.SetPaused(mapId, false);
        }

        // Своё освещение без смены дня и ночи.
        RemComp<LightCycleComponent>(map);
        RemComp<SunShadowCycleComponent>(map);
    }

    private void SpawnAtFreeTile(IcemoonPlanetRuleComponent comp, EntityUid map, EntProtoId proto, List<Box2> placed, Tile floor)
    {
        var pos = FindPosition(comp, Box2.UnitCentered, placed);
        var area = Box2.CenteredAround(pos + new Vector2(0.5f), new Vector2(7f));
        ReserveArea(map, area, floor);
        placed.Add(area);
        Spawn(proto, new EntityCoordinates(map, pos + new Vector2(0.5f)));
    }

    /// <summary>Кольцо снежных скал по краю карты.</summary>
    private void SpawnBorder(IcemoonPlanetRuleComponent comp, EntityUid map, Tile floor)
    {
        if (!TryComp<MapGridComponent>(map, out var grid))
            return;

        var radius = comp.BorderRadius;
        var r = (int) radius;
        var positions = new List<Vector2i>();
        for (var y = -(r + 2); y <= r + 2; y++)
        {
            for (var x = -(r + 2); x <= r + 2; x++)
            {
                var dist = MathF.Sqrt(x * x + y * y);
                if (dist >= radius - 0.5f && dist <= radius + 1.5f)
                    positions.Add(new Vector2i(x, y));
            }
        }

        var tiles = new List<(Vector2i, Tile)>(positions.Count);
        foreach (var pos in positions)
            tiles.Add((pos, floor));
        _maps.SetTiles(map, grid, tiles);
        foreach (var pos in positions)
            Spawn(comp.BorderWall, new EntityCoordinates(map, new Vector2(pos.X + 0.5f, pos.Y + 0.5f)));
    }

    /// <summary>Шаттл утилизаторов получает Ледяную луну; если шаттла нет — грузим и ставим к станции.</summary>
    private void ConnectShuttle(IcemoonPlanetRuleComponent comp, EntityUid surface)
    {
        var any = false;
        var consoles = EntityQueryEnumerator<LavalandShuttleConsoleComponent>();
        while (consoles.MoveNext(out _, out var console))
        {
            console.IcemoonMap = surface;
            console.IcemoonOutpostGrid = comp.OutpostGrid;
            any = true;
        }

        // Шаттл грузит лаваленд, если он есть в раунде (он мог ещё не стартовать).
        if (any || comp.ShuttleMap is not { } shuttlePath || EntityQueryEnumerator<Content.Server.Imperial.Lavaland.LavalandPlanet.LavalandPlanetRuleComponent>().MoveNext(out _))
            return;

        // Как у лаваленда: шаттл появляется на планете и сразу летит к станции.
        var surfaceMapId = Transform(surface).MapID;
        if (!_loader.TryLoadGrid(surfaceMapId, new ResPath(shuttlePath), out var shuttleGrid, offset: new Vector2(0f, -comp.LandingRadius * 0.8f)) || shuttleGrid == null)
            return;

        var loaded = EntityQueryEnumerator<LavalandShuttleConsoleComponent>();
        while (loaded.MoveNext(out _, out var console))
        {
            console.IcemoonMap = surface;
            console.IcemoonOutpostGrid = comp.OutpostGrid;
        }

        if (TryComp<ShuttleComponent>(shuttleGrid.Value.Owner, out var shuttle) && GetStationGrid() is { } station)
            _shuttle.FTLToDock(shuttleGrid.Value.Owner, shuttle, station);
    }

    private EntityUid? GetStationGrid()
    {
        var query = EntityQueryEnumerator<StationDataComponent>();
        while (query.MoveNext(out var stationUid, out _))
        {
            if (_station.GetLargestGrid(stationUid) is { } grid)
                return grid;
        }
        return null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<IcemoonPlanetRuleComponent>();
        while (query.MoveNext(out _, out var comp))
        {
            if (comp.PendingAtmosRebuild.Count == 0)
                continue;

            foreach (var gridUid in comp.PendingAtmosRebuild.ToArray())
            {
                if (!TryComp<GridAtmosphereComponent>(gridUid, out var gridAtmos) || !TryComp<MapGridComponent>(gridUid, out var gridComp))
                {
                    comp.PendingAtmosRebuild.Remove(gridUid);
                    continue;
                }
                if (gridAtmos.Tiles.Count == 0)
                    continue;
                _atmos.RebuildGridAtmosphere((gridUid, gridAtmos, gridComp));
                comp.PendingAtmosRebuild.Remove(gridUid);
            }
        }
    }

    private Vector2 FindPosition(IcemoonPlanetRuleComponent comp, Box2 localBounds, List<Box2> placed)
    {
        for (var i = 0; i < 50; i++)
        {
            var pos = RandomPosition(comp);
            var bounds = localBounds.Translated(pos).Enlarged(5f);
            if (!placed.Exists(b => b.Intersects(bounds)))
                return pos;
        }
        return RandomPosition(comp);
    }

    private Vector2 FindFreePosition(IcemoonPlanetRuleComponent comp, List<Box2> a, List<Box2> b)
    {
        for (var i = 0; i < 50; i++)
        {
            var pos = RandomPosition(comp);
            var bounds = Box2.CenteredAround(pos, new Vector2(7f));
            if (!a.Exists(x => x.Intersects(bounds)) && !b.Exists(x => x.Intersects(bounds)))
                return pos;
        }
        return RandomPosition(comp);
    }

    private Vector2 RandomPosition(IcemoonPlanetRuleComponent comp)
    {
        var angle = _random.NextFloat() * MathF.Tau;
        var dist = comp.MinStructureDistance + _random.NextFloat() * (comp.MaxStructureDistance - comp.MinStructureDistance);
        return new Vector2(MathF.Round(MathF.Cos(angle) * dist), MathF.Round(MathF.Sin(angle) * dist));
    }
}
