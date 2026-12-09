using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.Plumbing;

/// <summary>/obj/machinery/plumbing/acclimator: набирает объём, греет или охлаждает до нужной температуры и только тогда отдаёт.</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingAcclimatorComponent : Component
{
    [DataField]
    public float TargetTemperature = 300f;

    [DataField]
    public float MaxVolume = 200f;

    [ViewVariables]
    public ImperialAcclimatorState State = ImperialAcclimatorState.Filling;
}

public enum ImperialAcclimatorState : byte
{
    Filling,
    Heating,
    Cooling,
    Emptying,
}

/// <summary>/obj/machinery/plumbing/filter: выбранные реагенты уходят влево или вправо, остальное — прямо.</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingFilterComponent : Component
{
    [DataField]
    public List<string> Left = new();

    [DataField]
    public List<string> Right = new();
}

/// <summary>/obj/machinery/plumbing/splitter: сколько единиц за раз уходит прямо, влево и вправо.</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingSplitterComponent : Component
{
    public const int MaxTransfer = 9;

    [DataField]
    public int Straight = 5;

    [DataField]
    public int Left = 5;

    [DataField]
    public int Right = 5;
}

/// <summary>/obj/machinery/plumbing/disposer: уничтожает реагенты с заданной скоростью.</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingDisposerComponent : Component
{
    public const float MaxRate = 25f;

    [DataField]
    public bool On;

    [DataField]
    public float Rate = 5f;
}

/// <summary>/obj/machinery/plumbing/synthesizer: производит один выбранный реагент.</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingSynthesizerComponent : Component
{
    [DataField(required: true)]
    public List<string> Reagents = new();

    [DataField]
    public string? Reagent;

    /// <summary>possible_amounts: 0–5.</summary>
    [DataField]
    public int Amount = 5;
}

/// <summary>
/// /obj/machinery/plumbing/reaction_chamber: держит реагенты раздельно, пока не наберутся все нужные,
/// затем смешивает при заданной температуре. Катализаторы остаются внутри.
/// </summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingReactionChamberComponent : Component
{
    [DataField]
    public Dictionary<string, float> Required = new();

    [DataField]
    public Dictionary<string, float> Catalysts = new();

    [DataField]
    public float TargetTemperature = 300f;

    [ViewVariables]
    public bool Emptying;
}

/// <summary>/obj/machinery/plumbing/pill_press: фасует таблетки или бутылочки.</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingPillPressComponent : Component
{
    public const float MinVolume = 5f;

    [DataField]
    public float Volume = 10f;

    [DataField]
    public string ProductName = "factory";

    /// <summary>pill или bottle.</summary>
    [DataField]
    public string Product = "pill";

    [DataField]
    public uint PillType;

    [DataField]
    public EntProtoId PillPrototype = "Pill";

    [DataField]
    public EntProtoId BottlePrototype = "ChemistryEmptyBottle01";

    /// <summary>MAX_FLOOR_PRODUCTS: дальше на полу копить не будет.</summary>
    [DataField]
    public int MaxFloorProducts = 10;
}

/// <summary>/obj/machinery/plumbing/bottler: наливает в тару позади себя, полную выставляет вперёд, неподходящую — вбок.</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingBottlerComponent : Component
{
    [DataField]
    public float Amount = 10f;
}

/// <summary>/obj/machinery/plumbing/grinder_chemical: перемалывает или выжимает всё, что на него бросят.</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingGrinderComponent : Component
{
    [DataField]
    public bool Juice;

    [DataField]
    public float UpdateGrinderRange = 0.45f;
}

/// <summary>/obj/machinery/plumbing/fermenter: делает выпивку из урожая (distill_reagent TG).</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingFermenterComponent : Component
{
    /// <summary>id семян → реагент, как distill_reagent у растений TG.</summary>
    [DataField(required: true)]
    public Dictionary<string, string> Distill = new();

    /// <summary>amount = potency × 0.25.</summary>
    [DataField]
    public float PotencyFactor = 0.25f;

    [DataField]
    public float UpdateFermenterRange = 0.45f;
}

/// <summary>/obj/machinery/plumbing/buffer: копит до порога и отдаёт только когда готовы все соседние буферы.</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingBufferComponent : Component
{
    [DataField]
    public float ActivationVolume = 100f;

    [ViewVariables]
    public ImperialBufferMode Mode = ImperialBufferMode.Unready;
}

public enum ImperialBufferMode : byte
{
    Unready,
    Idle,
    Ready,
}

/// <summary>/obj/machinery/plumbing/sender: блюспейс-маяк, отправляет всё принятое на связанный приёмник.</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingSenderComponent : Component
{
    [ViewVariables]
    public EntityUid? Target;
}

/// <summary>/obj/machinery/plumbing/receiver: блюспейс-приёмник химикатов.</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingReceiverComponent : Component;

/// <summary>Буфер мультитула: последний приёмник, который к нему «привязали».</summary>
[RegisterComponent]
public sealed partial class ImperialPlumbingLinkerComponent : Component
{
    [ViewVariables]
    public EntityUid? Receiver;
}
