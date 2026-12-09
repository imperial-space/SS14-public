using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared.Imperial.Achievements;

/// <summary>
/// /datum/award (code/datums/achievements): достижение или счёт. Значения игроков хранятся на сервере в файлах,
/// а не в базе данных.
/// </summary>
[Prototype]
public sealed partial class ImperialAchievementPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    [DataField]
    public SpriteSpecifier Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/Imperial/Achievements/achievements.rsi"), "default");

    /// <summary>category: Bosses, Jobs, Skills, Misc, Scores.</summary>
    [DataField]
    public string Category = "Misc";

    /// <summary>/datum/award/score: счёт копится, есть таблица рекордов.</summary>
    [DataField]
    public bool Score;

    /// <summary>/datum/award/score/progress: счёт — число разных записей (виды рыб).</summary>
    [DataField]
    public bool Progress;

    /// <summary>track_high_scores.</summary>
    [DataField]
    public bool HighScores = true;

    /// <summary>kill_achievement: выдаётся всем игрокам рядом, когда умирает моб одного из этих прототипов.</summary>
    [DataField]
    public List<EntProtoId> Kills = new();

    /// <summary>Легион TG: только когда из прототипов Kills не осталось живых.</summary>
    [DataField]
    public bool RequireLast;
}

public static class ImperialAchievements
{
    /// <summary>GLOB.achievement_categories.</summary>
    public static readonly string[] Categories = { "Bosses", "Jobs", "Skills", "Misc", "Scores" };

    /// <summary>GLOB.achievement_sounds: звук и громкость.</summary>
    public static readonly (string Id, string Path, float Volume)[] Sounds =
    {
        ("ping", "/Audio/Imperial/Achievements/glockenspiel_ping.ogg", -3f),
        ("jingle", "/Audio/Imperial/Achievements/beeps_jingle.ogg", -3f),
        ("tada", "/Audio/Imperial/Achievements/tada_fanfare.ogg", -10f),
        ("none", "", 0f),
    };
}

[Serializable, NetSerializable]
public sealed class ImperialAchievementEntry
{
    public string Id = string.Empty;
    public int Value;
    /// <summary>times_achieved: сколько игроков получили.</summary>
    public int TimesAchieved;
    public List<string> ProgressEntries = new();
    public List<ImperialAchievementHighScore> HighScores = new();
}

[Serializable, NetSerializable]
public sealed class ImperialAchievementHighScore
{
    public string Name = string.Empty;
    public int Value;
}

/// <summary>Клиент просит открыть окно достижений.</summary>
[Serializable, NetSerializable]
public sealed class ImperialAchievementsRequestEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class ImperialAchievementsStateEvent(List<ImperialAchievementEntry> entries, string? mostUnlocked) : EntityEventArgs
{
    public readonly List<ImperialAchievementEntry> Entries = entries;
    /// <summary>most_unlocked_achievement.</summary>
    public readonly string? MostUnlocked = mostUnlocked;
}

/// <summary>Достижение получено: клиент играет выбранный звук.</summary>
[Serializable, NetSerializable]
public sealed class ImperialAchievementUnlockedEvent(string id) : EntityEventArgs
{
    public readonly string Id = id;
}
