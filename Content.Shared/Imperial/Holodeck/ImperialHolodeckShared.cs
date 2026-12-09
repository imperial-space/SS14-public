using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared.Imperial.Holodeck;

/// <summary>/datum/map_template/holodeck: программа голодека — раскладка комнаты 9×10 из шаблона TG.</summary>
[Prototype]
public sealed partial class ImperialHolodeckProgramPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>Раскладка, сконвертированная из _maps/templates/holodeck_*.dmm.</summary>
    [DataField(required: true)]
    public ResPath Layout;

    /// <summary>restricted: опасная программа, доступна только без защиты.</summary>
    [DataField]
    public bool Restricted;

    [DataField]
    public int Order;
}

[Serializable, NetSerializable]
public enum ImperialHolodeckUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class ImperialHolodeckProgramData
{
    public string Id = string.Empty;
    public string Name = string.Empty;
    public bool Restricted;
}

[Serializable, NetSerializable]
public sealed class ImperialHolodeckBuiState : BoundUserInterfaceState
{
    public List<ImperialHolodeckProgramData> Programs = new();
    public string Program = string.Empty;
    /// <summary>emagged: защиты сняты, видны опасные программы.</summary>
    public bool SafetyOff;
    /// <summary>can_toggle_safety: силиконы могут переключать защиту.</summary>
    public bool CanToggleSafety;
    public bool Linked;
}

[Serializable, NetSerializable]
public sealed class ImperialHolodeckLoadMessage(string program) : BoundUserInterfaceMessage
{
    public readonly string Program = program;
}

[Serializable, NetSerializable]
public sealed class ImperialHolodeckSafetyMessage : BoundUserInterfaceMessage;
