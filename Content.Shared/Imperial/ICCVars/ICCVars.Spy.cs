using Robust.Shared.Configuration;

namespace Content.Shared.Imperial.ICCVar;

public sealed partial class ICCVars
{
    /// <summary>spy_bounty_refresh_timer: минут между обновлениями заказов шпионов.</summary>
    public static readonly CVarDef<float> SpyBountyRefreshMinutes =
        CVarDef.Create("imperial.spy_bounty_refresh", 12f, CVar.SERVERONLY);

    /// <summary>spy_bounty_max_easy / medium / hard.</summary>
    public static readonly CVarDef<int> SpyBountyMaxEasy =
        CVarDef.Create("imperial.spy_bounty_max_easy", 4, CVar.SERVERONLY);

    public static readonly CVarDef<int> SpyBountyMaxMedium =
        CVarDef.Create("imperial.spy_bounty_max_medium", 2, CVar.SERVERONLY);

    public static readonly CVarDef<int> SpyBountyMaxHard =
        CVarDef.Create("imperial.spy_bounty_max_hard", 2, CVar.SERVERONLY);

    /// <summary>spy_bounty_hard_bounties_per_refresh: сколько трудных заказов добавляется за обновление.</summary>
    public static readonly CVarDef<float> SpyBountyHardPerRefresh =
        CVarDef.Create("imperial.spy_bounty_hard_per_refresh", 1f, CVar.SERVERONLY);

    /// <summary>spy_easy_reward_tc_threshold (SPY_LOWER_COST_THRESHOLD).</summary>
    public static readonly CVarDef<int> SpyEasyRewardThreshold =
        CVarDef.Create("imperial.spy_easy_reward_tc", 5, CVar.SERVERONLY);

    /// <summary>spy_hard_reward_tc_threshold (SPY_UPPER_COST_THRESHOLD + 1).</summary>
    public static readonly CVarDef<int> SpyHardRewardThreshold =
        CVarDef.Create("imperial.spy_hard_reward_tc", 13, CVar.SERVERONLY);

    /// <summary>
    /// Шанс, что в начале смены появятся шпионы (динамика TG «Spies»), если режим их сам не добавил.
    /// 0 — только режимом или вручную.
    /// </summary>
    public static readonly CVarDef<float> SpyRoundChance =
        CVarDef.Create("imperial.spy_round_chance", 0.15f, CVar.SERVERONLY);

    /// <summary>Шанс мидраунда «Obsession» за смену, если режим его сам не добавил.</summary>
    public static readonly CVarDef<float> ObsessedRoundChance =
        CVarDef.Create("imperial.obsessed_round_chance", 0.3f, CVar.SERVERONLY);

    /// <summary>Режимы через запятую, где шпионы и одержимые добавляются сами по шансам выше.</summary>
    public static readonly CVarDef<string> ExtraAntagPresets =
        CVarDef.Create("imperial.extra_antag_presets", "Secret,SecretPlus,Traitor,Survival,Extended,Greenshift,AllAtOnce,AllAtOncePlus,BloodBrother,ImperialChangeling", CVar.SERVERONLY);
}
