using Robust.Shared.Prototypes;

namespace Content.Shared.Imperial.CentCom;

/// <summary>
/// Шаблон оповещения Центрального Командования для команды centcomannounce.
/// В тексте доступна подстановка <c>{ $station }</c> — номер станции.
/// </summary>
[Prototype]
public sealed partial class CentComAnnouncePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Короткое описание для подсказки в консоли.</summary>
    [DataField(required: true)]
    public LocId Desc;

    [DataField(required: true)]
    public LocId Message;
}
