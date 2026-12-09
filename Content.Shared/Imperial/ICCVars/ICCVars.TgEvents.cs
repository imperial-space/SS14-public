using Robust.Shared.Configuration;

namespace Content.Shared.Imperial.ICCVar;

public sealed partial class ICCVars
{
    /// <summary>Мелкие события станции из TG идут своим планировщиком рядом с ванильным.</summary>
    public static readonly CVarDef<bool> TgEventsEnabled =
        CVarDef.Create("imperial.tg_events", true, CVar.SERVERONLY);
}
