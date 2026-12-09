using Robust.Shared.Configuration;

namespace Content.Shared.Imperial.ICCVar;

public sealed partial class ICCVars
{
    /// <summary>SSachievements.achievements_enabled.</summary>
    public static readonly CVarDef<bool> AchievementsEnabled =
        CVarDef.Create("imperial.achievements", true, CVar.SERVERONLY);

    /// <summary>/datum/preference/choiced/sound_achievement: ping, jingle, tada или none.</summary>
    public static readonly CVarDef<string> AchievementSound =
        CVarDef.Create("imperial.achievement_sound", "ping", CVar.CLIENTONLY | CVar.ARCHIVE);
}
