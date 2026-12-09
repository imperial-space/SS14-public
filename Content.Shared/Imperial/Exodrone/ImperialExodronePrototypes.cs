using Robust.Shared.Prototypes;

namespace Content.Shared.Imperial.Exodrone;

/// <summary>/datum/exploration_site: вид места для исследования.</summary>
[Prototype]
public sealed partial class ImperialExoSitePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public string Name = string.Empty;

    [DataField]
    public string Description = string.Empty;

    /// <summary>band_info: базовые показания сканера.</summary>
    [DataField]
    public Dictionary<string, int> Bands = new();

    /// <summary>site_traits: от них зависят события и приключения.</summary>
    [DataField]
    public List<string> Traits = new();

    /// <summary>fluff_type: список строк для пустых находок.</summary>
    [DataField]
    public string Fluff = "fluff_generic";

    /// <summary>trader — имя из trading_station_names, planet — тип из planet_types.</summary>
    [DataField]
    public string? Special;
}

public enum ImperialExoEventKind : byte
{
    Fluff,
    Resource,
    Danger,
    Trader,
}

/// <summary>/datum/exploration_event: простое событие на месте.</summary>
[Prototype]
public sealed partial class ImperialExoEventPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ImperialExoEventKind Kind;

    [DataField]
    public string Name = string.Empty;

    [DataField]
    public List<string> RequiredTraits = new();

    [DataField]
    public List<string> BlacklistedTraits = new();

    [DataField]
    public Dictionary<string, int> Bands = new();

    [DataField]
    public string? PointScanDescription;

    [DataField]
    public string? DeepScanDescription;

    [DataField]
    public string? DiscoveryLog;

    [DataField]
    public string Description = string.Empty;

    [DataField]
    public string ActionText = "Взаимодействовать";

    [DataField]
    public string IgnoreText = "Пропустить";

    [DataField]
    public string Image = "default";

    /// <summary>Ресурс и опасность: нужный инструмент.</summary>
    [DataField]
    public string? Tool;

    [DataField]
    public string HasToolDescription = string.Empty;

    [DataField]
    public string NoToolDescription = string.Empty;

    /// <summary>Ресурс: прототип предмета или id генератора добычи (imperialExoLoot).</summary>
    [DataField]
    public string? Loot;

    /// <summary>Ресурс: месторождение — случайный материал из списка «прототип → название».</summary>
    [DataField]
    public Dictionary<string, string> Materials = new();

    [DataField]
    public string SuccessLog = "Добыто.";

    [DataField]
    public float Delay = 30f;

    [DataField]
    public string DelayMessage = "Добыча ресурса...";

    [DataField]
    public int Amount = 1;

    /// <summary>Опасность.</summary>
    [DataField]
    public string HasToolActionText = "Сражаться";

    [DataField]
    public string NoToolActionText = "Перетерпеть";

    [DataField]
    public string AvoidLog = "Избежал опасности без повреждений.";

    [DataField]
    public float Damage = 30f;

    /// <summary>Подставить вместо BEAST случайное имя из alien_fauna.</summary>
    [DataField]
    public bool RandomBeast;

    /// <summary>Торговец: что хочет (одно из списка) и что даёт.</summary>
    [DataField]
    public Dictionary<string, string> Wants = new();

    [DataField]
    public Dictionary<string, string> Gives = new();

    [DataField]
    public bool RequiresTranslator = true;

    /// <summary>Отношение событий этого вида (base_weights TG).</summary>
    [DataField]
    public float Weight = 1f;
}

/// <summary>/datum/adventure_loot_generator.</summary>
[Prototype]
public sealed partial class ImperialExoLootPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Один случайный предмет из списка.</summary>
    [DataField]
    public List<EntProtoId> Items = new();

    /// <summary>Таблицы добычи техтоннелей (maintenance loot).</summary>
    [DataField]
    public List<string> Tables = new();

    /// <summary>Питомец в переноске.</summary>
    [DataField]
    public List<EntProtoId> Pets = new();

    [DataField]
    public EntProtoId Carrier = "PetCarrier";

    /// <summary>Если всё остальное пусто или недоступно — эта добыча.</summary>
    [DataField]
    public string? Fallback;
}

/// <summary>strings/exodrone.json.</summary>
[Prototype]
public sealed partial class ImperialExoFlavorPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public Dictionary<string, List<string>> Lists = new();

    [DataField]
    public List<ImperialExoPlanetType> Planets = new();
}

[DataDefinition]
public sealed partial class ImperialExoPlanetType
{
    [DataField]
    public string Name = string.Empty;

    [DataField]
    public string Description = string.Empty;

    [DataField]
    public bool Habitable;

    [DataField]
    public bool Civilized;

    [DataField]
    public bool Tech;
}
