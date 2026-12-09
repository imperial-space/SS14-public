using Content.Shared.Chemistry.Reagent;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Content.Shared.FixedPoint;

namespace Content.Shared.Imperial.Beekeeping;

/// <summary>/mob/living/basic/bee (code/modules/mob/living/basic/farm_animals/bee).</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ImperialBeeComponent : Component
{
    /// <summary>is_queen.</summary>
    [DataField, AutoNetworkedField]
    public bool Queen;

    /// <summary>beegent: реагент, который пчела впрыскивает жалом.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<ReagentPrototype>? Reagent;

    /// <summary>Цвет полосок: цвет реагента или BEE_DEFAULT_COLOUR.</summary>
    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#e5e500");

    /// <summary>beehome.</summary>
    [ViewVariables]
    public EntityUid? Home;

    /// <summary>Куда летит: улей или лоток.</summary>
    [ViewVariables]
    public EntityUid? Target;

    [ViewVariables]
    public TimeSpan NextThink;

    [ViewVariables]
    public TimeSpan NextPollinateSearch;

    /// <summary>Случайный реагент из токсинов при появлении (/mob/living/basic/bee/toxin).</summary>
    [DataField]
    public bool RandomToxin;

    [DataField]
    public TimeSpan PollinateSearchDelay = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan ThinkDelay = TimeSpan.FromSeconds(1);

    [DataField]
    public float ThinkChance = 0.85f;

    [DataField]
    public float FindTrayRange = 10f;

    [DataField]
    public float PollinateChance = 0.33f;

    [DataField]
    public float PollinateChance2 = 0.5f;
}

/// <summary>/obj/structure/beebox.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialApiaryComponent : Component
{
    public const string FramesContainer = "honey_frames";
    public const string CombsContainer = "honeycombs";
    public const string BeesContainer = "bees";

    /// <summary>BEEBOX_MAX_FRAMES.</summary>
    [DataField]
    public int MaxFrames = 3;

    /// <summary>bee_resources: 0..100.</summary>
    [ViewVariables]
    public int Resources;

    [ViewVariables]
    public EntityUid? Queen;

    /// <summary>bees: все пчёлы улья, и внутри, и снаружи.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Bees = new();

    [ViewVariables]
    public TimeSpan NextProcess;

    /// <summary>beebox/premade: при появлении — королева, рамки и полный рой.</summary>
    [DataField]
    public bool Premade;

    /// <summary>beebox/premade/random: со случайным реагентом.</summary>
    [DataField]
    public bool RandomReagent;

    [DataField]
    public TimeSpan ProcessDelay = TimeSpan.FromSeconds(2);
}

/// <summary>/obj/item/honey_frame.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialHoneyFrameComponent : Component
{
    /// <summary>honeycomb_capacity.</summary>
    [DataField]
    public int Capacity = 10;
}

/// <summary>/obj/item/food/honeycomb.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ImperialHoneycombComponent : Component
{
    /// <summary>honey_color: цвет мёда с реагентом, пусто — обычный мёд.</summary>
    [DataField, AutoNetworkedField]
    public Color? HoneyColor;
}

/// <summary>/obj/item/queen_bee: королева в руках.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ImperialQueenBeeItemComponent : Component
{
    [DataField, AutoNetworkedField]
    public ProtoId<ReagentPrototype>? Reagent;

    [DataField]
    public FixedPoint2 QueenItemInteractQuantity = 5;
}

/// <summary>/obj/item/bee_smoker.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ImperialBeeSmokerComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Fuel = 50;

    [DataField]
    public float MaxFuel = 50;

    [DataField, AutoNetworkedField]
    public bool Active;

    /// <summary>single_use_cost.</summary>
    [DataField]
    public float UseCost = 5;

    [ViewVariables]
    public TimeSpan NextBurn;

    [DataField]
    public TimeSpan BurnDelay = TimeSpan.FromSeconds(2);

    [DataField]
    public float SmokerAfterInteractRange = 0.6f;
}

/// <summary>Защищает от пчёл, если и голова, и костюм с этой меткой (THICKMATERIAL).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialBeeProofComponent : Component;

[Serializable, NetSerializable]
public enum ImperialBeeVisualLayers : byte
{
    Stripes,
    Honey,
}
