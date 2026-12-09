using Content.Shared.Imperial.Spy;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.Spy;

/// <summary>Динамика TG «Spies»: шпионы среди экипажа с общим списком заказов.</summary>
[RegisterComponent]
public sealed partial class ImperialSpyRuleComponent : Component
{
    /// <summary>SEND_SOUND(owner.current, 'sound/music/antag/spy.ogg').</summary>
    [DataField]
    public SoundSpecifier GreetSound = new SoundPathSpecifier("/Audio/Imperial/Spy/spy.ogg");

    [DataField]
    public EntProtoId CustomObjective = "ImperialSpyCustomObjective";

    [DataField]
    public EntProtoId ProtectObjective = "ImperialSpyProtectObjective";

    [DataField]
    public EntProtoId MartyrObjective = "ImperialSpyMartyrObjective";

    [DataField]
    public EntProtoId HijackObjective = "ImperialSpyHijackObjective";

    [DataField]
    public EntProtoId EscapeObjective = "ImperialSpyEscapeObjective";

    [DataField]
    public EntProtoId BackupAction = "ActionImperialSpyCreateUplink";

    [ViewVariables]
    public List<EntityUid> Spies = new();

    [DataField]
    public float GiveRandomObjectivesChance = 0.25f;

    [DataField]
    public float GiveRandomObjectivesChance2 = 0.10f;

    [DataField]
    public float GiveRandomObjectivesChance3 = 0.03f;
}

/// <summary>/datum/antagonist/spy на разуме.</summary>
[RegisterComponent]
public sealed partial class ImperialSpyComponent : Component
{
    /// <summary>bounties_claimed.</summary>
    [ViewVariables]
    public int BountiesClaimed;

    /// <summary>all_loot: названия полученных наград.</summary>
    [ViewVariables]
    public List<string> Loot = new();

    /// <summary>uplink_location: где искать аплинк.</summary>
    [ViewVariables]
    public string UplinkLocation = string.Empty;

    [ViewVariables]
    public EntityUid? Uplink;

    [DataField]
    public float AutoCreateUplinkChance = 0.5f;
}

/// <summary>Роль шпиона на сущности роли разума.</summary>
[RegisterComponent]
public sealed partial class ImperialSpyRoleComponent : Component;

/// <summary>/datum/component/spy_uplink: КПК, ручка или гарнитура шпиона.</summary>
[RegisterComponent]
public sealed partial class ImperialSpyUplinkComponent : Component
{
    /// <summary>spy_ref: разум шпиона-владельца.</summary>
    [ViewVariables]
    public EntityUid SpyMind;
}

/// <summary>Тело шпиона, которому не досталось аплинка: держит действие backup_uplink.</summary>
[RegisterComponent]
public sealed partial class ImperialSpyBackupUplinkComponent : Component
{
    [ViewVariables]
    public EntityUid? Action;
}

/// <summary>/datum/objective/custom: случайный текст из spy_objective.json.</summary>
[RegisterComponent]
public sealed partial class ImperialSpyCustomObjectiveComponent : Component
{
    [DataField]
    public ProtoId<ImperialSpyObjectiveFlavorPrototype> Flavor = "ImperialSpyObjectives";
}
