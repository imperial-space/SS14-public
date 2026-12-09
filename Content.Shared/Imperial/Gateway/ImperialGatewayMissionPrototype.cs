using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.Imperial.Gateway;

/// <summary>Гейтвей-миссия TG (_maps/RandomZLevels): готовая карта, куда ведут врата станции.</summary>
[Prototype]
public sealed partial class ImperialGatewayMissionPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public string Name = string.Empty;

    /// <summary>Раскладка, сконвертированная из .dmm (как домены битраннинга).</summary>
    [DataField(required: true)]
    public ResPath Layout;

    /// <summary>Температура воздуха карты, K: снежные миссии холодные.</summary>
    [DataField]
    public float Temperature = 293.15f;

    [DataField]
    public Color AmbientLight = Color.FromHex("#2a2a35");

    [DataField]
    public float Weight = 1f;
}
