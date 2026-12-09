using Robust.Shared.Prototypes;

namespace Content.Shared.Imperial.CentCom;

/// <summary>
/// Шаблон документа Центрального Командования для команды centcomsendpaper.
/// В тексте доступны подстановки <c>{ $station }</c>, <c>{ $date }</c>, <c>{ $operator }</c>,
/// <c>{ $captain }</c> и <c>{ $decision }</c>.
/// </summary>
[Prototype]
public sealed partial class CentComPaperPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Название документа: подсказка в консоли и имя распечатки на факсе.</summary>
    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Content;

    /// <summary>Шаблону нужен текст решения: без него команда документ не отправит.</summary>
    [DataField]
    public bool RequiresDecision;
}
