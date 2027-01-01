using Content.Shared.Imperial.CentCom.Types;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared.Imperial.CentCom;

/// <summary>
/// Поле автозаполнения для шаблонов ЦК. В тексте выглядит как название в фигурных скобках: <c>{номер станции}</c>.
/// </summary>
[Prototype]
public sealed partial class CentComFieldPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>Откуда берётся значение.</summary>
    [DataField(required: true)]
    public CentComFieldSource Source;

    /// <summary>Заголовок, под которым кнопка стоит в редакторе.</summary>
    [DataField(required: true)]
    public LocId Group;

    /// <summary>Порядок кнопки в редакторе.</summary>
    [DataField]
    public int Order;

    /// <summary>
    /// Регулярное выражение: по нему «Найти поля» узнаёт такое место в чужом тексте,
    /// а у номера станции — ещё и сам номер в её названии.
    /// </summary>
    [DataField]
    public string? Pattern;

    /// <summary>Чьё имя подставлять, если источник — экипаж.</summary>
    [DataField]
    public ProtoId<JobPrototype>? Job;

    /// <summary>Что подставить, если значения нет.</summary>
    [DataField]
    public LocId? Fallback;
}
