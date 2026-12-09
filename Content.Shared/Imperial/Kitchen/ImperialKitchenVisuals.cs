using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Kitchen;

[Serializable, NetSerializable]
public enum ImperialKitchenVisuals : byte
{
    Active,
    Open,
    StoveOn,

    /// <summary>На конфорке стоит кастрюля.</summary>
    StovePot,

    /// <summary>Заполненность кастрюли на плите, 0..1.</summary>
    StovePotFill,

    /// <summary>Цвет содержимого кастрюли на плите.</summary>
    StovePotColor,

    /// <summary>Содержимое кастрюли кипит.</summary>
    StoveBoiling,

    /// <summary>На включённой сковороде-гриле что-то жарится.</summary>
    GriddleSizzling,
}
