using System.Linq;
using Content.Server.Imperial.StationTraits;
using Content.Server.Power.EntitySystems;
using Content.Shared.GameTicking;
using Content.Shared.Imperial.Exodrone;
using Robust.Shared.ContentPack;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.Imperial.Exodrone;

/// <summary>
/// Экспедиционные дроны TG (code/modules/explorer_drone): сканеры находят места в дальнем космосе,
/// дроны летают к ним с площадок, исследуют события и проходят текстовые приключения, привозя добычу.
/// Мир (места и сканирование) общий на раунд, как глобальные списки TG.
/// </summary>
public sealed partial class ImperialExodroneSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IResourceManager _resources = default!;
    [Dependency] private readonly PowerReceiverSystem _power = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;

    /// <summary>MAX_SCAN_DISTANCE.</summary>
    private const int MaxScanDistance = 10;
    private static readonly TimeSpan BasePointScan = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan BaseDeepScan = TimeSpan.FromMinutes(3);
    private static readonly ResPath AdventureDir = new("/Imperial/Exodrone/Adventures/");
    private const string FlavorId = "ImperialExodroneFlavor";

    /// <summary>exoscanner_bands: названия полос сканера.</summary>
    public static readonly string[] AllBands =
    {
        "Plasma absorption band", "Hydrocarbons/Molecular oxygen", "Narrow-band radio waves", "Exotic Radiation", "Increased Density",
    };

    /// <summary>exodrone_tool_metadata.</summary>
    public static readonly string[] AllTools = { "welder", "translator", "laser", "multitool", "drill" };

    private static readonly TimeSpan PowerCheckDelay = TimeSpan.FromSeconds(1);

    private const float CheckDishPulsarRange = 2f;

    /// <summary>/datum/scan_condition.</summary>
    public enum ScanCondition : byte
    {
        Nebula,
        Pulsar,
        AsteroidBelt,
        BlackHole,
        Easy,
    }

    /// <summary>/datum/exploration_site.</summary>
    public sealed class Site
    {
        public int Id;
        public string Name = string.Empty;
        public string Description = string.Empty;
        public string Coordinates = string.Empty;
        public int Distance = 1;
        public bool Revealed;
        public bool PointScanComplete;
        public bool DeepScanComplete;
        public Dictionary<string, int> Bands = new();
        public List<string> Traits = new();
        public string Fluff = "fluff_generic";
        public List<ImperialExoEventInstance> Events = new();
        public List<ScanCondition> Conditions = new();

        public string DisplayName => Revealed ? Name : "Аномалия";
    }

    private enum ScanType : byte
    {
        Wide,
        Point,
        Deep,
    }

    /// <summary>/datum/exoscan.</summary>
    private sealed class Scan
    {
        public ScanType Type;
        public Site? Target;
        public float Power;
        public TimeSpan End;
    }

    private readonly List<Site> _sites = new();
    private readonly List<ImperialExoAdventureEntry> _adventures = new();
    private Scan? _scan;
    private int _wideBand = 1;
    private int _nextSite;
    private int _nextEvent;
    private TimeSpan _nextPowerCheck;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
        LoadAdventures();
        InitializeDrone();
        InitializeUi();
    }

    private void Reset()
    {
        _sites.Clear();
        _scan = null;
        _wideBand = 1;
        _nextSite = 0;
        _nextEvent = 0;
        foreach (var entry in _adventures)
            entry.Placed = false;
    }

    /// <summary>load_adventures(): все JSON из Resources/Imperial/Exodrone/Adventures.</summary>
    private void LoadAdventures()
    {
        _adventures.Clear();
        foreach (var path in _resources.ContentFindFiles(AdventureDir))
        {
            if (path.Extension != "json")
                continue;
            try
            {
                var raw = _resources.ContentFileReadAllText(path);
                if (System.Text.Json.Nodes.JsonNode.Parse(raw) is not System.Text.Json.Nodes.JsonObject json)
                    continue;
                var entry = new ImperialExoAdventureEntry
                {
                    Filename = path.Filename,
                    RawJson = raw,
                    Name = json["adventure_name"]?.GetValue<string>() ?? path.Filename,
                    Version = json["version"]?.GetValue<int>() ?? 0,
                };
                if (json["required_site_traits"] is System.Text.Json.Nodes.JsonArray traits)
                    entry.RequiredTraits.AddRange(traits.Select(t => t?.GetValue<string>()).OfType<string>());
                _adventures.Add(entry);
            }
            catch (Exception e)
            {
                Log.Error($"Failed to load exodrone adventure {path}: {e}");
            }
        }
    }

    private ImperialExoFlavorPrototype? Flavor => _proto.TryIndex<ImperialExoFlavorPrototype>(FlavorId, out var flavor) ? flavor : null;

    public string PickFlavor(string list, string fallback = "")
    {
        return Flavor?.Lists.TryGetValue(list, out var strings) == true && strings.Count > 0 ? _random.Pick(strings) : fallback;
    }

    public Site? GetSite(int? id) => id == null ? null : _sites.FirstOrDefault(s => s.Id == id);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        UpdateDrones(now);

        if (_scan == null)
            return;

        if (now >= _nextPowerCheck)
        {
            _nextPowerCheck = now + PowerCheckDelay;
            // update_scan_power(): антенн стало меньше — сканирование срывается.
            var power = _scan.Target != null ? ScanPower(_scan.Target.Conditions) : ScanPower(null);
            if (power + 0.001f < _scan.Power)
            {
                _scan = null;
                var consoles = EntityQueryEnumerator<ImperialExoscannerConsoleComponent>();
                while (consoles.MoveNext(out _, out var console))
                    console.Failed = true;
                UpdateAllUis();
                return;
            }
        }

        if (now >= _scan.End)
            ResolveScan();
    }

    #region Места

    /// <summary>generate_exploration_sites(): пачка мест на текущей дальности широкого сканирования.</summary>
    private void GenerateSites()
    {
        var band = _wideBand;
        var count = 1 + _random.Next(band - 1, band + 2);
        var protos = _proto.EnumeratePrototypes<ImperialExoSitePrototype>().ToList();
        if (protos.Count == 0)
            return;

        for (var i = 0; i < count; i++)
            _sites.Add(CreateSite(_random.Pick(protos), band));

        _wideBand++;
    }

    private Site CreateSite(ImperialExoSitePrototype proto, int band)
    {
        var site = new Site
        {
            Id = ++_nextSite,
            Name = proto.Name,
            Description = proto.Description,
            Traits = new List<string>(proto.Traits),
            Bands = new Dictionary<string, int>(proto.Bands),
            Fluff = proto.Fluff,
            Distance = Math.Max(band + _random.Pick(new[] { -1, 0, 1, 2 }), 1),
            Coordinates = $"ℓ:{_random.Next(0, 361)}°,𝑏:{_random.Next(0, 91)}°",
        };

        if (proto.Special == "trader")
        {
            var name = PickFlavor("trading_station_names", "Безымянная");
            site.Name = $"торговая станция «{name}»";
            site.Description = site.Description.Replace("RANDOMIZED_NAME", name);
        }
        else if (proto.Special == "planet" && Flavor is { Planets.Count: > 0 } flavor)
        {
            var planet = _random.Pick(flavor.Planets);
            site.Name = planet.Name;
            site.Description = planet.Description;
            if (planet.Habitable)
                site.Traits.Add("habitable");
            if (planet.Civilized)
                site.Traits.Add("civilized");
            if (planet.Tech)
                site.Traits.Add("technology present");
        }

        GenerateEvents(site);

        // generate_scan_conditions(): pick(3;0, 2;1, 1;2).
        var roll = _random.Next(6);
        var conditions = roll < 3 ? 0 : roll < 5 ? 1 : 2;
        var possible = Enum.GetValues<ScanCondition>().ToList();
        for (var i = 0; i < conditions && possible.Count > 0; i++)
            site.Conditions.Add(_random.PickAndTake(possible));

        return site;
    }

    /// <summary>generate_events(): сначала приключение, затем события по весам категорий.</summary>
    private void GenerateEvents(Site site)
    {
        var adventures = _adventures.Where(a => a.ValidFor(site.Traits)).ToList();
        if (adventures.Count > 0)
        {
            var entry = _random.Pick(adventures);
            if (entry.Create() is { } adventure && adventure.Validate())
            {
                entry.Placed = true;
                AddEvent(site, new ImperialExoEventInstance
                {
                    Id = $"e{++_nextEvent}",
                    Adventure = adventure,
                    Name = adventure.Name,
                    DiscoveryLog = "Обнаружено нечто неожиданное.",
                    Bands = new Dictionary<string, int>(adventure.BandModifiers),
                });
            }
        }

        var weights = new Dictionary<ImperialExoEventKind, float>
        {
            [ImperialExoEventKind.Fluff] = 2,
            [ImperialExoEventKind.Danger] = 2,
            [ImperialExoEventKind.Trader] = 1 + site.Distance * 0.3f,
            [ImperialExoEventKind.Resource] = 1 + site.Distance * 0.3f,
        };

        var min = (int) Math.Ceiling(0.4 * site.Distance + 0.2);
        var count = _random.Next(min, min + 3);
        for (var i = 0; i < count; i++)
        {
            var kind = PickWeighted(weights);
            if (kind == ImperialExoEventKind.Fluff)
            {
                AddEvent(site, new ImperialExoEventInstance { Id = $"e{++_nextEvent}", Name = "fluff" });
                continue;
            }

            var viable = _proto.EnumeratePrototypes<ImperialExoEventPrototype>()
                .Where(e => e.Kind == kind && e.RequiredTraits.All(site.Traits.Contains) && !e.BlacklistedTraits.Any(site.Traits.Contains))
                .ToList();
            if (viable.Count == 0)
                continue;

            AddEvent(site, CreateEvent(_random.Pick(viable)));
        }
    }

    private ImperialExoEventKind PickWeighted(Dictionary<ImperialExoEventKind, float> weights)
    {
        var roll = _random.NextFloat() * weights.Values.Sum();
        foreach (var (kind, weight) in weights)
        {
            roll -= weight;
            if (roll <= 0)
                return kind;
        }
        return weights.Keys.Last();
    }

    private ImperialExoEventInstance CreateEvent(ImperialExoEventPrototype proto)
    {
        var instance = new ImperialExoEventInstance
        {
            Id = $"e{++_nextEvent}",
            Proto = proto,
            Amount = proto.Amount,
            Name = proto.Name,
            Description = proto.Description,
            DiscoveryLog = proto.DiscoveryLog,
            SuccessLog = proto.SuccessLog,
            AvoidLog = proto.AvoidLog,
            Bands = new Dictionary<string, int>(proto.Bands),
        };

        if (proto.Wants.Count > 0)
            instance.Wanted = _random.Pick(proto.Wants.Keys.ToList());
        if (proto.Gives.Count > 0)
            instance.Given = _random.Pick(proto.Gives.Keys.ToList());

        if (proto.Materials.Count > 0)
        {
            instance.Material = _random.Pick(proto.Materials.Keys.ToList());
            var name = proto.Materials[instance.Material];
            instance.Name = $"Месторождение: {name}";
            instance.DiscoveryLog = $"Обнаружено крупное месторождение: {name}.";
            instance.SuccessLog = $"Добыто: {name}.";
            instance.Description = $"Вы находите богатое поверхностное месторождение: {name}.";
        }

        if (proto.RandomBeast)
        {
            var beast = PickFlavor("alien_fauna", "неизвестный зверь");
            instance.Description = instance.Description.Replace("BEAST", beast);
            instance.AvoidLog = instance.AvoidLog?.Replace("BEAST", beast);
        }

        return instance;
    }

    /// <summary>add_event(): полосы события прибавляются к полосам места.</summary>
    private static void AddEvent(Site site, ImperialExoEventInstance instance)
    {
        site.Events.Add(instance);
        foreach (var (band, value) in instance.Bands)
            site.Bands[band] = site.Bands.GetValueOrDefault(band) + value;
    }

    /// <summary>display_description(): описание места плюс находки точечного и глубокого сканирования.</summary>
    private static string SiteDescription(Site site)
    {
        if (!site.Revealed)
            return "Нет данных";

        var parts = new List<string> { site.Description };
        foreach (var e in site.Events)
        {
            var deep = e.Adventure?.DeepScanDescription ?? e.Proto?.DeepScanDescription;
            var point = e.Proto?.PointScanDescription;
            if (site.DeepScanComplete && !string.IsNullOrEmpty(deep))
                parts.Add(deep);
            else if (site.PointScanComplete && !string.IsNullOrEmpty(point))
                parts.Add(point);
        }
        return string.Join("\n", parts);
    }

    public ImperialExoSiteData SiteData(Site site, bool exploration = false)
    {
        var data = new ImperialExoSiteData
        {
            Id = site.Id,
            Name = site.DisplayName,
            Coordinates = site.Coordinates,
            Description = SiteDescription(site),
            Distance = site.Distance,
            Revealed = site.Revealed,
            PointScanComplete = site.PointScanComplete,
            DeepScanComplete = site.DeepScanComplete,
            Bands = site.PointScanComplete ? new Dictionary<string, int>(site.Bands) : new(),
        };

        if (exploration)
        {
            foreach (var e in site.Events)
            {
                if (e.Visited && IsTargetable(e))
                    data.Events.Add(new ImperialExoNamed { Id = e.Id, Name = e.Name });
            }
        }

        return data;
    }

    private List<ImperialExoSiteData> AllSiteData() => _sites.Select(s => SiteData(s)).ToList();

    #endregion

    #region Сканирование

    private List<EntityUid> ReadyDishes()
    {
        var dishes = new List<EntityUid>();
        var query = EntityQueryEnumerator<ImperialExoscannerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.Anchored && _power.IsPowered(uid))
                dishes.Add(uid);
        }
        return dishes;
    }

    /// <summary>calculate_scan_power(): сумма мощности антенн с учётом условий места.</summary>
    private float ScanPower(List<ScanCondition>? conditions)
    {
        var dishes = ReadyDishes();
        var total = 0f;
        foreach (var dish in dishes)
        {
            var power = Comp<ImperialExoscannerComponent>(dish).Power;
            foreach (var condition in conditions ?? new())
            {
                power *= CheckDish(dish, condition, dishes);
                if (power <= 0)
                    break;
            }
            total += power;
        }
        return total;
    }

    /// <summary>check_dish() условий сканирования.</summary>
    private float CheckDish(EntityUid dish, ScanCondition condition, List<EntityUid> dishes)
    {
        var xform = Transform(dish);
        switch (condition)
        {
            case ScanCondition.Nebula:
                // Антенны не ближе 15 клеток друг к другу.
                var pos = _transform.GetMapCoordinates(dish);
                foreach (var other in dishes)
                {
                    if (other == dish)
                        continue;
                    var otherPos = _transform.GetMapCoordinates(other);
                    if (otherPos.MapId == pos.MapId && (otherPos.Position - pos.Position).Length() < 15)
                        return 0;
                }
                return 1;
            case ScanCondition.Pulsar:
                // Рядом (2 клетки) не должно быть работающих машин.
                foreach (var ent in _lookup.GetEntitiesInRange(dish, CheckDishPulsarRange))
                {
                    if (ent != dish && HasComp<Content.Server.Power.Components.ApcPowerReceiverComponent>(ent) && _power.IsPowered(ent))
                        return 0;
                }
                return 1;
            case ScanCondition.AsteroidBelt:
                // Антенна должна стоять вне станции.
                return _places.OnStation(dish) ? 0 : 1;
            case ScanCondition.BlackHole:
                // Не меньше 7 стен вокруг.
                if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
                    return 0;
                var tile = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
                var walls = 0;
                for (var dx = -1; dx <= 1; dx++)
                for (var dy = -1; dy <= 1; dy++)
                {
                    var anchored = _map.GetAnchoredEntitiesEnumerator(grid, gridComp, tile + new Vector2i(dx, dy));
                    while (anchored.MoveNext(out var ent))
                    {
                        if (ent != dish
                            && TryComp<Robust.Shared.Physics.Components.PhysicsComponent>(ent, out var body) && body.Hard && body.CanCollide)
                        {
                            walls++;
                            break;
                        }
                    }
                }
                return walls > 6 ? 1 : 0;
            case ScanCondition.Easy:
                return 2;
        }
        return 1;
    }

    public static string ConditionDescription(ScanCondition condition) => condition switch
    {
        ScanCondition.Nebula => "Место внутри необычно плотной туманности. Чтобы снизить шум, расставьте антенны не ближе 15 клеток друг к другу.",
        ScanCondition.Pulsar => "Пульсар рядом с местом требует защиты антенн от электромагнитных помех. Рядом с антенной не должно быть работающих машин.",
        ScanCondition.AsteroidBelt => "Пояс астероидов закрывает прямую видимость со станции. Антенны должны стоять вне станции.",
        ScanCondition.BlackHole => "Чёрная дыра на фоне требует точной фокусировки. Окружите антенны хотя бы 7 стенами.",
        _ => "Место очень легко просканировать — мощность всех антенн удваивается.",
    };

    /// <summary>WIDE_SCAN_COST: min((band² / power) × 2 минуты, 10 минут).</summary>
    private static TimeSpan WideScanTime(int band, float power) =>
        TimeSpan.FromSeconds(Math.Min(band * band / power * 120, 600));

    private bool StartScan(ScanType type, Site? target)
    {
        if (_scan != null || ReadyDishes().Count == 0)
            return false;

        var power = target != null ? ScanPower(target.Conditions) : ScanPower(null);
        if (power <= 0)
            return false;

        var time = type switch
        {
            ScanType.Wide => WideScanTime(_wideBand, power),
            ScanType.Point => BasePointScan / power,
            _ => BaseDeepScan * target!.Distance / power,
        };

        _scan = new Scan { Type = type, Target = target, Power = power, End = _timing.CurTime + time };
        return true;
    }

    /// <summary>resolve_scan().</summary>
    private void ResolveScan()
    {
        var scan = _scan!;
        _scan = null;
        switch (scan.Type)
        {
            case ScanType.Wide:
                GenerateSites();
                break;
            case ScanType.Point:
                scan.Target!.Revealed = true;
                scan.Target.PointScanComplete = true;
                break;
            case ScanType.Deep:
                scan.Target!.Revealed = true;
                scan.Target.DeepScanComplete = true;
                break;
        }
        UpdateAllUis();
    }

    private string ScanDescription(Scan scan) => scan.Type switch
    {
        ScanType.Wide => "Широкое: сканирование сферы от 1 а. е. вокруг станции.",
        ScanType.Point => $"Точечное сканирование: {scan.Target!.DisplayName}",
        _ => $"Глубокое сканирование: {scan.Target!.DisplayName}",
    };

    #endregion
}
