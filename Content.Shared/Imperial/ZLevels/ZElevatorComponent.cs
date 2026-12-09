using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared.Imperial.ZLevels;

/// <summary>
/// Грузовой лифт: платформа Size×Size клеток с центром в этой сущности. Ездит по шахте (открытое пространство
/// или пустота над и под платформой) и везёт всё незакреплённое, что на ней стоит. С платформы не падают.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ZElevatorComponent : Component
{
    [DataField]
    public int Size = 3;

    /// <summary>Время на один этаж.</summary>
    [DataField]
    public TimeSpan TravelTime = TimeSpan.FromSeconds(4);

    /// <summary>Клик и Alt-клик по платформе, кнопки вызова. Выключено — лифтом управляет только его консоль.</summary>
    [DataField]
    public bool ManualControl = true;

    /// <summary>Без своих звуков и всплывающих надписей при отправке и прибытии (их даёт консоль).</summary>
    [DataField]
    public bool Quiet;

    /// <summary>Карта этажа, куда едет лифт (только сервер).</summary>
    [ViewVariables]
    public EntityUid? Target;

    [ViewVariables]
    public TimeSpan NextMove;

    /// <summary>Сила тряски камеры пассажиров в пути (0 — без тряски).</summary>
    [DataField]
    public float ShakeStrength;

    /// <summary>Как часто трясёт камеру в пути.</summary>
    [DataField]
    public TimeSpan ShakeInterval = TimeSpan.FromSeconds(0.25);

    [ViewVariables]
    public TimeSpan NextShake;

    [ViewVariables]
    public bool ShakeFlip;

    /// <summary>
    /// Невидимая точка обзора на этаже, куда лифт перейдёт следующим шагом: пассажиры подписаны на неё заранее,
    /// чтобы при переносе этаж уже был у клиента, а не показывался космос (только сервер).
    /// </summary>
    [ViewVariables]
    public EntityUid? Preloader;

    /// <summary>Когда убрать точку обзора после прибытия.</summary>
    [ViewVariables]
    public TimeSpan PreloaderUntil;
}
