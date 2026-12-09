using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Gateway.Components;
using Content.Server.Gateway.Systems;
using Content.Server.Imperial.Bitrunning;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Imperial.Gateway;
using Content.Shared.Imperial.ICCVar;
using Content.Shared.Maps;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.Imperial.GatewayMissions;

/// <summary>Врата на стороне миссии (/obj/machinery/gateway/away).</summary>
[RegisterComponent]
public sealed partial class ImperialGatewayMissionGateComponent : Component
{
    /// <summary>wait TG: до этого времени врата «калибруются» и недоступны.</summary>
    [ViewVariables]
    public TimeSpan EnableAt;
}

/// <summary>
/// Гейтвей-миссии TG (code/modules/awaymissions/zlevel.dm, gateway.dm): в начале смены на отдельной карте строится
/// одна случайная готовая миссия; её врата появляются в списке ванильных врат станции через gateway_delay.
/// </summary>
public sealed class ImperialGatewayMissionSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IMapManager _mapManager = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly ITileDefinitionManager _tiles = default!;
    [Dependency] private readonly AtmosphereSystem _atmos = default!;
    [Dependency] private readonly BitrunningDomainLoaderSystem _layouts = default!;
    [Dependency] private readonly Content.Server.Decals.DecalSystem _decals = default!;
    [Dependency] private readonly GatewaySystem _gateway = default!;
    [Dependency] private readonly MapSystem _map = default!;
    [Dependency] private readonly MetaDataSystem _meta = default!;
    [Dependency] private readonly PowerReceiverSystem _power = default!;
    [Dependency] private readonly TransformSystem _transform = default!;

    private readonly List<EntityUid> _loaded = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _loaded.Clear());
    }

    public IEnumerable<ImperialGatewayMissionPrototype> Missions => _proto.EnumeratePrototypes<ImperialGatewayMissionPrototype>();

    /// <summary>createRandomZlevel(): одна миссия на смену, если на станции есть врата.</summary>
    private void OnRoundStarted(RoundStartedEvent ev)
    {
        if (!_cfg.GetCVar(ICCVars.GatewayMissions) || !StationHasGateway())
            return;

        var missions = Missions.ToList();
        if (missions.Count == 0)
            return;

        var total = missions.Sum(m => m.Weight);
        var roll = _random.NextFloat() * total;
        var chosen = missions[^1];
        foreach (var mission in missions)
        {
            roll -= mission.Weight;
            if (roll <= 0)
            {
                chosen = mission;
                break;
            }
        }

        Load(chosen, TimeSpan.FromMinutes(_cfg.GetCVar(ICCVars.GatewayMissionDelay)));
    }

    private bool StationHasGateway()
    {
        var query = EntityQueryEnumerator<GatewayComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!HasComp<ImperialGatewayMissionGateComponent>(uid))
                return true;
        }
        return false;
    }

    /// <summary>Построить миссию на новой карте. Врата миссии включатся через delay.</summary>
    public EntityUid? Load(ImperialGatewayMissionPrototype mission, TimeSpan delay)
    {
        var layout = _layouts.GetLayout(mission.Layout);
        if (layout == null)
            return null;

        var mapUid = _map.CreateMap(out var mapId);
        _meta.SetEntityName(mapUid, Loc.GetString("imperial-gateway-mission-map", ("name", mission.Name)));
        _map.SetAmbientLight(mapId, mission.AmbientLight);

        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = mission.Temperature };
        air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
        _atmos.SetMapAtmosphere(mapUid, false, air);

        var gridEnt = _mapManager.CreateGridEntity(mapId);
        var grid = gridEnt.Owner;
        _meta.SetEntityName(grid, mission.Name);
        var gravity = EnsureComp<GravityComponent>(grid);
        gravity.Enabled = true;
        Dirty(grid, gravity);

        var tiles = new List<(Vector2i, Tile)>();
        var tileCache = new Dictionary<string, Tile?>();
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

                var pos = new Vector2i(col, y);
                if (!tileCache.TryGetValue(cell.Tile, out var tile))
                {
                    tile = cell.Tile != "Space" && _tiles.TryGetDefinition(cell.Tile, out var def) ? new Tile(def.TileId) : null;
                    tileCache[cell.Tile] = tile;
                }
                if (tile is { } t)
                    tiles.Add((pos, t));

                foreach (var (proto, deg) in cell.Entities)
                    spawns.Add((pos, proto, deg));
            }
        }

        _map.SetTiles(grid, gridEnt.Comp, tiles);
        // У нового грида своя вакуумная атмосфера — снимаем, тогда действует воздух карты.
        RemComp<Content.Shared.Atmos.Components.GridAtmosphereComponent>(grid);

        var missing = new HashSet<string>();
        var created = new List<EntityUid>();
        foreach (var (pos, proto, deg) in spawns)
        {
            if (proto.StartsWith('#'))
            {
                _decals.TryAddDecal(proto.Substring(1), new EntityCoordinates(grid, pos.X, pos.Y), out _, rotation: Angle.FromDegrees(deg), cleanable: false);
                continue;
            }
            if (!_proto.HasIndex<EntityPrototype>(proto))
            {
                missing.Add(proto);
                continue;
            }

            var ent = Spawn(proto, new EntityCoordinates(grid, pos.X + 0.5f, pos.Y + 0.5f));
            if (deg != 0f)
                _transform.SetLocalRotation(ent, Angle.FromDegrees(deg));
            created.Add(ent);
        }

        foreach (var ent in created)
        {
            // Проводку карт TG не переносим: машины миссии работают без сети.
            if (TryComp<ApcPowerReceiverComponent>(ent, out var receiver))
                _power.SetNeedsPower(ent, false, receiver);

            if (TryComp<ImperialGatewayMissionGateComponent>(ent, out var gate) && TryComp<GatewayComponent>(ent, out var gatewayComp))
            {
                gate.EnableAt = _timing.CurTime + delay;
                _gateway.SetDestinationName(ent, FormattedMessage.FromUnformatted(mission.Name), gatewayComp);
                _gateway.SetEnabled(ent, delay <= TimeSpan.Zero, gatewayComp);
            }
        }

        if (missing.Count > 0)
            Log.Warning($"Гейтвей-миссия {mission.ID}: пропущены неизвестные прототипы: {string.Join(", ", missing)}");

        _loaded.Add(mapUid);
        _gateway.UpdateAllGateways();
        Log.Info($"Загружена гейтвей-миссия {mission.ID}, врата откроются через {delay.TotalMinutes:0} мин.");
        return mapUid;
    }

    /// <summary>Recalibration: по истечении задержки врата миссии становятся доступны.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ImperialGatewayMissionGateComponent, GatewayComponent>();
        var changed = false;
        while (query.MoveNext(out var uid, out var gate, out var gateway))
        {
            if (gateway.Enabled || now < gate.EnableAt)
                continue;
            _gateway.SetEnabled(uid, true, gateway);
            changed = true;
        }

        if (changed)
            _gateway.UpdateAllGateways();
    }
}
