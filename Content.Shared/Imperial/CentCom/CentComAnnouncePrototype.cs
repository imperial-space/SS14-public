using Robust.Shared.Prototypes;

namespace Content.Shared.Imperial.CentCom;

/// <summary>
/// Стартовый шаблон оповещения Центрального Командования: попадает в общий список, пока на сервере нет своего файла.
/// Подстановка <c>{ $station }</c> становится полем автозаполнения «номер станции».
/// </summary>
[Prototype]
public sealed partial class CentComAnnouncePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Название шаблона в списке.</summary>
    [DataField(required: true)]
    public LocId Desc;

    /// <summary>Раздел списка.</summary>
    [DataField(required: true)]
    public LocId Section;

    [DataField(required: true)]
    public LocId Message;

    [DataField]
    public Color Color = Color.Gold;
}
