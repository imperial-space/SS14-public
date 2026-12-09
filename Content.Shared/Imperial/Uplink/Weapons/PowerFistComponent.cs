using Robust.Shared.GameStates;

namespace Content.Shared.Imperial.Uplink.Weapons;

/// <summary>
/// Силовой кулак: газовый поршень добавляет урон и отбрасывает цель.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class PowerFistComponent : Component
{
    [DataField]
    public string TankSlot = "gas_tank";

    /// <summary>1 — низкое, 2 — среднее, 3 — высокое давление.</summary>
    [DataField, AutoNetworkedField]
    public int Pressure = 1;

    /// <summary>
    /// Молей газа за удар на единицу давления. В TG gas_per_fist = 3 при баллоне ~17,5 моль;
    /// баллоны SS14 в разы меньше (кислородный 2,05 моль), поэтому значение пересчитано.
    /// </summary>
    [DataField]
    public float GasPerFist = 0.25f;

    /// <summary>force кулака.</summary>
    [DataField]
    public float Force = 20f;
}
