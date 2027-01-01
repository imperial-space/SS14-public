using Robust.Shared.Prototypes;

namespace Content.Shared.Imperial.CentCom;

/// <summary>
/// Стартовый шаблон документа Центрального Командования: попадает в общий список, пока на сервере нет своего файла.
/// Подстановки <c>{ $station }</c>, <c>{ $date }</c>, <c>{ $operator }</c>, <c>{ $captain }</c> и
/// <c>{ $decision }</c> становятся полями автозаполнения.
/// </summary>
[Prototype]
public sealed partial class CentComPaperPrototype : IPrototype
{
    public const string DefaultStampState = "paper_stamp-centcom";
    public static readonly Color DefaultStampColor = Color.FromHex("#BB3232");

    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Название шаблона в списке и имя распечатки на факсе.</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>Раздел списка.</summary>
    [DataField(required: true)]
    public LocId Section;

    [DataField(required: true)]
    public LocId Content;

    /// <summary>Состояние спрайта печати; пусто — без печати.</summary>
    [DataField]
    public string StampState = DefaultStampState;

    [DataField]
    public Color StampColor = DefaultStampColor;
}
