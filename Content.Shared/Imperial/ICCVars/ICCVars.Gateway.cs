using Robust.Shared.Configuration;

namespace Content.Shared.Imperial.ICCVar;

public sealed partial class ICCVars
{
    /// <summary>roundstart_away TG: загружать в начале смены одну случайную гейтвей-миссию.</summary>
    public static readonly CVarDef<bool> GatewayMissions =
        CVarDef.Create("imperial.gateway_missions", true, CVar.SERVERONLY);

    /// <summary>gateway_delay TG: через сколько минут после начала смены врата миссии откроются.</summary>
    public static readonly CVarDef<float> GatewayMissionDelay =
        CVarDef.Create("imperial.gateway_mission_delay", 30f, CVar.SERVERONLY);
}
