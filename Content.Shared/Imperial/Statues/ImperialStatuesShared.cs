using Content.Shared.DoAfter;
using Content.Shared.Materials;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Statues;

/// <summary>/obj/structure/statue: статуя из материала (code/modules/art/statues.dm).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialStatueComponent : Component
{
    /// <summary>custom_materials: из чего высекается и что остаётся при разборе (по 100 единиц на лист).</summary>
    [DataField]
    public ProtoId<MaterialPrototype>? Material;

    [DataField]
    public int Sheets = 5;

    /// <summary>uncarveable: нельзя высечь из блока.</summary>
    [DataField]
    public bool Uncarveable;

    [DataField]
    public float StatueInteractDoAfterDelay = 4f;
}

/// <summary>/obj/structure/statue/custom: статуя по образцу — клиент копирует облик образца в сером цвете материала.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ImperialCustomStatueComponent : Component
{
    /// <summary>Образец, если он ещё существует: облик копируется с него.</summary>
    [DataField, AutoNetworkedField]
    public NetEntity? Source;

    /// <summary>Прототип образца — запасной облик, если самого образца у клиента нет.</summary>
    [DataField, AutoNetworkedField]
    public EntProtoId? Model;

    [DataField, AutoNetworkedField]
    public Color Color = Color.White;
}

/// <summary>/obj/structure/carving_block.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ImperialCarvingBlockComponent : Component
{
    [DataField(required: true)]
    public ProtoId<MaterialPrototype> Material;

    /// <summary>completion: доля готовности 0..1.</summary>
    [DataField, AutoNetworkedField]
    public float Completion;

    /// <summary>current_target: образец для статуи.</summary>
    [ViewVariables]
    public EntityUid? Target;

    [ViewVariables]
    public EntProtoId? TargetPrototype;

    [ViewVariables]
    public string TargetName = string.Empty;

    /// <summary>current_preset_type: готовая статуя.</summary>
    [ViewVariables]
    public EntProtoId? Preset;
}

/// <summary>/obj/item/chisel.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialChiselComponent : Component
{
    /// <summary>sculpting_time.</summary>
    [DataField]
    public TimeSpan SculptingTime = TimeSpan.FromSeconds(30);

    [ViewVariables]
    public EntityUid? PreparedBlock;

    [ViewVariables]
    public EntityUid? TrackedUser;

    [ViewVariables]
    public bool Sculpting;

    [ViewVariables]
    public int Step;
}

/// <summary>Шаг резьбы: sculpting_period.</summary>
[Serializable, NetSerializable]
public sealed partial class ImperialSculptDoAfterEvent : SimpleDoAfterEvent;

/// <summary>welder: разрезать статую.</summary>
[Serializable, NetSerializable]
public sealed partial class ImperialStatueSliceDoAfterEvent : SimpleDoAfterEvent;
