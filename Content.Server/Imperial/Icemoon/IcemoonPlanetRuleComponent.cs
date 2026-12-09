using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.Icemoon;

/// <summary>
/// Ледяная луна TG (Icebox, datums/mapgen/Cavegens/IcemoonCaves.dm): поверхность и подземелье — две карты-планеты,
/// связанные Z-уровнями. Шахтёрский шаттл садится в центр поверхности.
/// </summary>
[RegisterComponent]
public sealed partial class IcemoonPlanetRuleComponent : Component
{
    public const string Stack = "icemoon";

    [DataField]
    public string SurfaceBiome = "ImperialIcemoonSurface";

    [DataField]
    public string UndergroundBiome = "ImperialIcemoonUnderground";

    /// <summary>icemoon/deep: нижние пещеры.</summary>
    [DataField]
    public string DeepBiome = "ImperialIcemoonDeep";

    /// <summary>surface/forested (черта станции «лес»): ели, сухие деревья, цветы, олени.</summary>
    [DataField]
    public string ForestedBiome = "ImperialIcemoonSurfaceForested";

    [DataField]
    public float ForestedChance = 0.15f;

    [DataField]
    public List<string> ForestedMobLayers = new();

    /// <summary>forever_storm (черта «вечная метель»): метель без конца и холоднее на 40 K.</summary>
    [DataField]
    public float EndlessStormChance = 0.05f;

    /// <summary>STATION_TRAIT_BRIGHT_DAY: поверхность заметно светлее.</summary>
    [DataField]
    public float BrightDayChance = 0.1f;

    [DataField]
    public Color BrightDayLight = Color.FromHex("#D8E4F5");

    [DataField]
    public Color SurfaceLight = Color.FromHex("#9FB4D6");

    [DataField]
    public Color UndergroundLight = Color.FromHex("#2A3346");

    [DataField]
    public Color DeepLight = Color.FromHex("#1C2232");

    /// <summary>ICEMOON_DEFAULT_ATMOS: o2=17; n2=63; TEMP=180.</summary>
    [DataField]
    public float Oxygen = 17f;

    [DataField]
    public float Nitrogen = 63f;

    [DataField]
    public float Temperature = 180f;

    [DataField]
    public List<string> SurfaceOreLayers = new();

    [DataField]
    public List<string> UndergroundOreLayers = new();

    [DataField]
    public List<string> SurfaceMobLayers = new();

    [DataField]
    public List<string> UndergroundMobLayers = new();

    [DataField]
    public List<string> DeepOreLayers = new();

    [DataField]
    public List<string> DeepMobLayers = new();

    /// <summary>Руины поверхности и подземелья (грид-карты), раскладываются случайно.</summary>
    [DataField]
    public List<string> SurfaceRuins = new();

    [DataField]
    public List<string> UndergroundRuins = new();

    /// <summary>Руины TG в раскладках dmm2domain (Resources/Imperial/Icemoon/Ruins): случайная выборка.</summary>
    [DataField]
    public List<string> SurfaceLayouts = new();

    [DataField]
    public List<string> UndergroundLayouts = new();

    /// <summary>Раскладки, которые есть всегда (пещера вендиго).</summary>
    [DataField]
    public List<string> RequiredSurfaceLayouts = new();

    [DataField]
    public List<string> RequiredUndergroundLayouts = new();

    [DataField]
    public List<string> RequiredDeepLayouts = new();

    /// <summary>always_spawn_with = PLACE_BELOW: руина поверхности и её подземная часть одна над другой (трапы совпадают).</summary>
    [DataField]
    public List<string> PairedSurfaceLayouts = new();

    [DataField]
    public List<string> PairedUndergroundLayouts = new();

    /// <summary>Сколько случайных руин на поверхности и в подземелье.</summary>
    [DataField]
    public int SurfaceLayoutCount = 6;

    [DataField]
    public int UndergroundLayoutCount = 8;

    [DataField]
    public int DeepLayoutCount = 6;

    /// <summary>Мегафауна подземелья (weighted_megafauna_spawn_list).</summary>
    [DataField]
    public List<EntProtoId> UndergroundMegafauna = new();

    [DataField]
    public List<EntProtoId> SurfaceMegafauna = new();

    [DataField]
    public List<EntProtoId> DeepMegafauna = new();

    /// <summary>Аванпост переработки в центре поверхности: к нему стыкуется шаттл утилизаторов.</summary>
    [DataField]
    public string? OutpostMap;

    [ViewVariables]
    public EntityUid? OutpostGrid;

    /// <summary>Шаттл утилизаторов, если лаваленд его ещё не загрузил.</summary>
    [DataField]
    public string? ShuttleMap;

    /// <summary>Пары трапов между поверхностью и подземельем.</summary>
    [DataField]
    public int Ladders = 10;

    [DataField]
    public EntProtoId LadderPrototype = "ZLadder";

    /// <summary>openspace/icemoon: провалы с поверхности в подземелье (порода под ними срыта).</summary>
    [DataField]
    public int Chasms = 8;

    [DataField]
    public float ChasmRadius = 2.5f;

    [DataField]
    public string ChasmTile = "FloorImperialOpenSpace";

    /// <summary>Площадка посадки шаттла в центре поверхности.</summary>
    [DataField]
    public float LandingRadius = 14f;

    [DataField]
    public float MinStructureDistance = 30f;

    [DataField]
    public float MaxStructureDistance = 180f;

    [DataField]
    public float BorderRadius = 200f;

    [DataField]
    public EntProtoId BorderWall = "WallRockSnow";

    [DataField]
    public string FloorTile = "FloorSnow";

    [ViewVariables]
    public EntityUid? SurfaceMap;

    [ViewVariables]
    public EntityUid? UndergroundMap;

    [ViewVariables]
    public EntityUid? DeepMap;

    public List<EntityUid> PendingAtmosRebuild = new();
}

/// <summary>Метка карт Ледяной луны (как LavalandMapComponent для лаваленда).</summary>
[RegisterComponent]
public sealed partial class IcemoonMapComponent : Component
{
    [ViewVariables]
    public bool Underground;
}
