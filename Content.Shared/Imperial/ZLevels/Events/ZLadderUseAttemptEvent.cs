namespace Content.Shared.Imperial.ZLevels.Events;

/// <summary>
/// Кто-то собирается пройти трапом. Поднимается на самом трапе и на том, куда он ведёт.
/// Отмена — проход закрыт (например, запертый люк); сообщение показывает отменивший.
/// </summary>
[ByRefEvent]
public record struct ZLadderUseAttemptEvent(EntityUid User, bool GoingUp, bool Cancelled = false);
