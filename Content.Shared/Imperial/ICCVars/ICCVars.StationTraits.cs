using Robust.Shared.Configuration;

namespace Content.Shared.Imperial.ICCVar;

public sealed partial class ICCVars
{
    /// <summary>Выбирать ли особенности станции (station traits TG) на каждую смену.</summary>
    public static readonly CVarDef<bool> StationTraitsEnabled =
        CVarDef.Create("imperial.station_traits", true, CVar.SERVERONLY);

    /// <summary>
    /// Бюджеты особенностей по видам: «бюджет:вес» через запятую, как POSITIVE_STATION_TRAITS в game_options.txt TG.
    /// </summary>
    public static readonly CVarDef<string> StationTraitsPositiveBudget =
        CVarDef.Create("imperial.station_traits_positive", "0:8,1:4,2:2,3:1", CVar.SERVERONLY);

    public static readonly CVarDef<string> StationTraitsNeutralBudget =
        CVarDef.Create("imperial.station_traits_neutral", "0:10,1:10,2:3,2.5:1", CVar.SERVERONLY);

    public static readonly CVarDef<string> StationTraitsNegativeBudget =
        CVarDef.Create("imperial.station_traits_negative", "0:8,1:4,2:2,3:1", CVar.SERVERONLY);
}
