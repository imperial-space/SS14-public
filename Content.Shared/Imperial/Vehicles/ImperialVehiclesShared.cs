using Content.Shared.DoAfter;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Vehicles;

/// <summary>
/// Условия езды транспорта TG (code/modules/vehicles): ключ (keytype), разрешённые клетки (allowed_turf_typecache),
/// батарея (motorized wheelchair). Не выполнены — транспорт стоит. Общий, чтобы скорость считалась одинаково
/// на клиенте и сервере.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ImperialVehicleRequirementsComponent : Component
{
    /// <summary>Слот ItemSlots с ключом (ключ ATV, весло лодки).</summary>
    [DataField]
    public string? KeySlot;

    /// <summary>Едет только по клеткам с этими тайл-сущностями (лава, вода).</summary>
    [DataField]
    public List<EntProtoId> AllowedTiles = new();

    /// <summary>Слот с батареей; без заряда транспорт стоит.</summary>
    [DataField]
    public string? CellSlot;

    /// <summary>Расход батареи в секунду езды, доля от полного заряда.</summary>
    [DataField]
    public float CellDrain = 0.01f;

    /// <summary>Лодка: сам транспорт и седок не касаются лавы под ними (LAVA_PROOF).</summary>
    [DataField]
    public bool Floating;

    /// <summary>atom_break(): дымит, если урон больше этой доли от прочности.</summary>
    [DataField]
    public float? SmokeAtDamage;

    /// <summary>Мотор: звук окружения включается, когда есть седок.</summary>
    [DataField]
    public bool Engine;

    [DataField, AutoNetworkedField]
    public bool Blocked;

    /// <summary>Множитель скорости (коляска с сервоприводами).</summary>
    [DataField, AutoNetworkedField]
    public float SpeedMultiplier = 1f;

    [ViewVariables]
    public TimeSpan NextCheck;

    [ViewVariables]
    public TimeSpan NextMessage;

    [ViewVariables]
    public EntityUid? FloatingRider;

    [ViewVariables]
    public bool EngineRunning;

    [DataField]
    public TimeSpan MessageDelay = TimeSpan.FromSeconds(2);
}

/// <summary>/obj/vehicle/ridden/wheelchair/motorized: сервоприводы дают скорость, конденсатор — экономию батареи.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ImperialMotorizedChairComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<int> ServoTiers = new() { 1, 1 };

    [DataField, AutoNetworkedField]
    public int CapacitorTier = 1;

    [DataField, AutoNetworkedField]
    public bool PanelOpen;
}

/// <summary>/obj/vehicle/ridden/lavaboat/dragon: убирается в бутылку.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialDragonBoatComponent : Component
{
    [DataField]
    public EntProtoId Bottle = "ImperialShipInABottle";

    [DataField]
    public TimeSpan DragonBoatVerbsDelay = TimeSpan.FromSeconds(2);
}

/// <summary>/obj/item/ship_in_a_bottle.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialShipInABottleComponent : Component
{
    [DataField]
    public EntProtoId Boat = "ImperialVehicleDragonBoat";
}

[Serializable, NetSerializable]
public sealed partial class ImperialDragonBoatBottleDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public enum ImperialMotorizedChairVisuals : byte
{
    Fast,
}

public sealed class SharedImperialVehiclesSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialVehicleRequirementsComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    private void OnRefreshSpeed(Entity<ImperialVehicleRequirementsComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        var multiplier = ent.Comp.Blocked ? 0f : ent.Comp.SpeedMultiplier;
        args.ModifySpeed(multiplier, multiplier);
    }
}
