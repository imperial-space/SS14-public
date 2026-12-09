using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared.Imperial.Vehicles;

/// <summary>
/// Где на транспорте сидит ездок в зависимости от направления (смещение на экране, в тайлах).
/// Нужен для больших спрайтов, где транспорт нарисован не по центру (спидбайк TG).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialRiderOffsetComponent : Component
{
    [DataField]
    public Dictionary<Direction, Vector2> Offsets = new();
}
