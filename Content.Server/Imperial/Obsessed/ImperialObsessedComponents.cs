using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.Obsessed;

/// <summary>Мидраунд «Obsession» TG: одержимый появляется среди живого экипажа.</summary>
[RegisterComponent]
public sealed partial class ImperialObsessedRuleComponent : Component
{
    /// <summary>stinger_sound: 'sound/music/antag/creepalert.ogg'.</summary>
    [DataField]
    public SoundSpecifier GreetSound = new SoundPathSpecifier("/Audio/Imperial/Obsessed/creepalert.ogg");

    /// <summary>objectives_to_generate: сколько целей выбирается до «убить одержимость».</summary>
    [DataField]
    public int ObjectivesToGenerate = 3;

    [DataField]
    public EntProtoId KillObjective = "ImperialObsessedKillObjective";

    [DataField]
    public EntProtoId SpendTimeObjective = "ImperialObsessedSpendTimeObjective";

    [DataField]
    public EntProtoId PolaroidObjective = "ImperialObsessedPolaroidObjective";

    [DataField]
    public EntProtoId HugObjective = "ImperialObsessedHugObjective";

    [DataField]
    public EntProtoId HeirloomObjective = "ImperialObsessedHeirloomObjective";

    [DataField]
    public EntProtoId JealousObjective = "ImperialObsessedJealousObjective";

    /// <summary>Разумы одержимых этого правила — для итогов раунда.</summary>
    [ViewVariables]
    public List<EntityUid> Obsessed = new();
}

/// <summary>
/// /datum/brain_trauma/special/obsessed на разуме: кто одержимость, сколько времени рядом, сколько объятий.
/// </summary>
[RegisterComponent]
public sealed partial class ImperialObsessedComponent : Component
{
    /// <summary>obsession: тело цели.</summary>
    [ViewVariables]
    public EntityUid Obsession;

    [ViewVariables]
    public EntityUid ObsessionMind;

    [ViewVariables]
    public string ObsessionName = string.Empty;

    /// <summary>viewing: одержимость сейчас в поле зрения.</summary>
    [ViewVariables]
    public bool Viewing;

    /// <summary>total_time_creeping: только для итогов раунда.</summary>
    [ViewVariables]
    public TimeSpan TotalTimeCreeping;

    [ViewVariables]
    public TimeSpan TimeSpentAway;

    /// <summary>obsession_hug_count.</summary>
    [ViewVariables]
    public int HugCount;

    /// <summary>attachedobsessedobj: цель «провести время рядом», таймер которой тикает травма.</summary>
    [ViewVariables]
    public EntityUid? SpendTimeObjective;

    /// <summary>Семейная реликвия одержимости на момент получения травмы.</summary>
    [ViewVariables]
    public EntityUid? Heirloom;

    [ViewVariables]
    public TimeSpan NextTick;
}

/// <summary>Метка на теле одержимости: ловит объятия и пристальные взгляды одержимых.</summary>
[RegisterComponent]
public sealed partial class ImperialObsessionComponent : Component
{
    /// <summary>Разумы, одержимые этим телом.</summary>
    [ViewVariables]
    public List<EntityUid> ObsessedMinds = new();

    [DataField]
    public TimeSpan StareDelay = TimeSpan.FromSeconds(0.3);

    [DataField]
    public float StareChance = 0.5f;
}

/// <summary>Роль одержимого на сущности роли разума.</summary>
[RegisterComponent]
public sealed partial class ImperialObsessedRoleComponent : Component;

/// <summary>Цели одержимого: цель берётся из травмы владельца при выдаче.</summary>
[RegisterComponent]
public sealed partial class ImperialObsessedObjectiveComponent : Component
{
    [DataField(required: true)]
    public ImperialObsessedObjectiveKind Kind;

    /// <summary>Разум одержимости (для jealous — коллега, у которого её выбрали).</summary>
    [ViewVariables]
    public EntityUid? ObsessionMind;

    [ViewVariables]
    public string ObsessionName = string.Empty;

    /// <summary>spendtime: timer = 1800 + pick(-600, 0) децисекунд.</summary>
    [ViewVariables]
    public TimeSpan TimeTotal;

    [ViewVariables]
    public TimeSpan TimeLeft;

    /// <summary>hug: hugs_needed = rand(4, 6).</summary>
    [ViewVariables]
    public int HugsNeeded;

    /// <summary>heirloom_thief: steal_target.</summary>
    [ViewVariables]
    public EntityUid? Heirloom;

    [DataField]
    public float ObjectiveAssignedSpendTimeChance = 0.5f;
}

public enum ImperialObsessedObjectiveKind : byte
{
    Kill,
    SpendTime,
    Polaroid,
    Hug,
    Heirloom,
    Jealous,
}

/// <summary>Тело одержимого: через него ловится речь (handle_speech травмы).</summary>
[RegisterComponent]
public sealed partial class ImperialObsessedSpeakerComponent : Component
{
    [ViewVariables]
    public EntityUid Mind;

    [DataField]
    public TimeSpan SpeechTime = TimeSpan.FromSeconds(6);

    [DataField]
    public float SpeechChance = 0.25f;
}
