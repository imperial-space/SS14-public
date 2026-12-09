using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Plumbing;

/// <summary>
/// /datum/component/plumbing TG: машина, подключённая к трубам. Стороны даны для машины, смотрящей на юг,
/// и поворачиваются вместе с ней. Demand — откуда машина забирает, Supply — куда отдаёт.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ImperialPlumberComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<Direction> Demand = new();

    [DataField, AutoNetworkedField]
    public List<Direction> Supply = new();

    /// <summary>ducting_layer: 1–5, по умолчанию средний.</summary>
    [DataField, AutoNetworkedField]
    public int Layer = 3;

    /// <summary>Многослойный коллектор: подключается ко всем слоям сразу.</summary>
    [DataField, AutoNetworkedField]
    public bool AllLayers;

    /// <summary>Решение, из которого машина отдаёт и в которое принимает.</summary>
    [DataField]
    public string Solution = "plumbing";

    /// <summary>distinct_reagent_cap: сколько разных реагентов принимать одновременно.</summary>
    [DataField]
    public int DistinctCap = int.MaxValue;

    /// <summary>Без питания машина не принимает и не работает.</summary>
    [DataField]
    public bool NeedsPower = true;

    [DataField, AutoNetworkedField]
    public Color DemandColor = Color.FromHex("#ff0000");

    [DataField, AutoNetworkedField]
    public Color SupplyColor = Color.FromHex("#0000ff");
}

/// <summary>/obj/machinery/duct: труба на одном из пяти слоёв, соединения считаются сами.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ImperialDuctComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Layer = 3;

    /// <summary>Соединения: 1 — север, 2 — юг, 4 — восток, 8 — запад.</summary>
    [ViewVariables, AutoNetworkedField]
    public byte Connections;
}

public static class ImperialPlumbing
{
    public const int Layers = 5;

    /// <summary>Сдвиг слоя в пикселях, как pixel_x/pixel_y труб TG.</summary>
    public static int LayerOffset(int layer) => (Math.Clamp(layer, 1, Layers) - 3) * 5;

    /// <summary>Номер слоя → бит в именах состояний TG (north-1, north-2, north-4…).</summary>
    public static int LayerBit(int layer) => 1 << (Math.Clamp(layer, 1, Layers) - 1);
}

[Serializable, NetSerializable]
public enum ImperialPlumbingVisuals : byte
{
    /// <summary>Строка состояния основного слоя спрайта (acclimator_hot, buffer_green…).</summary>
    State,

    /// <summary>Цвет оверлея синтезатора — цвет выбранного реагента.</summary>
    OverlayColor,
}

[Serializable, NetSerializable]
public enum ImperialPlumbingUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum ImperialPlumbingControlKind : byte
{
    Number,
    Toggle,
    Choice,
    Reagents,
    Text,
}

/// <summary>Один элемент настройки машины в общем окне сантехники.</summary>
[Serializable, NetSerializable]
public sealed class ImperialPlumbingControl
{
    public string Id = string.Empty;
    public string Label = string.Empty;
    public ImperialPlumbingControlKind Kind;

    public float Value;
    public float Min;
    public float Max;
    public float Step = 1;

    public bool Enabled;

    public string Selected = string.Empty;
    public List<ImperialPlumbingOption> Options = new();

    /// <summary>Список реагентов: id, имя, количество (0 — без количества), отметка (катализатор).</summary>
    public List<ImperialPlumbingReagentEntry> Reagents = new();
    public bool WithAmount;
    public string? MarkLabel;

    public string Text = string.Empty;
}

[Serializable, NetSerializable]
public sealed class ImperialPlumbingUiState(string status, List<ImperialPlumbingReagentEntry> contents, float volume, float maxVolume, float temperature,
    List<ImperialPlumbingControl> controls) : BoundUserInterfaceState
{
    public readonly string Status = status;
    public readonly List<ImperialPlumbingReagentEntry> Contents = contents;
    public readonly float Volume = volume;
    public readonly float MaxVolume = maxVolume;
    public readonly float Temperature = temperature;
    public readonly List<ImperialPlumbingControl> Controls = controls;
}

[Serializable, NetSerializable]
public sealed class ImperialPlumbingSetNumberMessage(string id, float value) : BoundUserInterfaceMessage
{
    public readonly string Id = id;
    public readonly float Value = value;
}

[Serializable, NetSerializable]
public sealed class ImperialPlumbingToggleMessage(string id) : BoundUserInterfaceMessage
{
    public readonly string Id = id;
}

[Serializable, NetSerializable]
public sealed class ImperialPlumbingChooseMessage(string id, string option) : BoundUserInterfaceMessage
{
    public readonly string Id = id;
    public readonly string Option = option;
}

[Serializable, NetSerializable]
public sealed class ImperialPlumbingAddReagentMessage(string id, string reagent, float amount) : BoundUserInterfaceMessage
{
    public readonly string Id = id;
    public readonly string Reagent = reagent;
    public readonly float Amount = amount;
}

[Serializable, NetSerializable]
public sealed class ImperialPlumbingRemoveReagentMessage(string id, string reagent) : BoundUserInterfaceMessage
{
    public readonly string Id = id;
    public readonly string Reagent = reagent;
}

[Serializable, NetSerializable]
public sealed class ImperialPlumbingMarkReagentMessage(string id, string reagent) : BoundUserInterfaceMessage
{
    public readonly string Id = id;
    public readonly string Reagent = reagent;
}

[Serializable, NetSerializable]
public sealed class ImperialPlumbingTextMessage(string id, string text) : BoundUserInterfaceMessage
{
    public readonly string Id = id;
    public readonly string Text = text;
}

[Serializable, NetSerializable]
public sealed class ImperialPlumbingOption
{
    public string Id = string.Empty;
    public string Name = string.Empty;
}

[Serializable, NetSerializable]
public sealed class ImperialPlumbingReagentEntry
{
    public string Id = string.Empty;
    public string Name = string.Empty;
    public float Amount;
    public bool Marked;
}
