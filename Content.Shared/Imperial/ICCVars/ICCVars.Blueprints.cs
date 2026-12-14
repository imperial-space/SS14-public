using Robust.Shared.Configuration;

namespace Content.Shared.Imperial.ICCVar;

public sealed partial class ICCVars
{
    /// <summary>
    /// Папка чертежей построек в данных клиента.
    /// </summary>
    public static readonly CVarDef<string> BlueprintFolder =
        CVarDef.Create("imperial.blueprint_folder", "/Blueprints", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Наибольшая длина названия чертежа.
    /// </summary>
    public static readonly CVarDef<int> BlueprintMaxNameLength =
        CVarDef.Create("imperial.blueprint_max_name_length", 40, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Больше построек в чертеже не бывает: огромный чужой файл не должен подвесить клиент.
    /// </summary>
    public static readonly CVarDef<int> BlueprintMaxEntries =
        CVarDef.Create("imperial.blueprint_max_entries", 400, CVar.CLIENTONLY | CVar.ARCHIVE);
}
