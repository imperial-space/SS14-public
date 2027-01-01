using Robust.Shared.Configuration;

namespace Content.Shared.Imperial.ICCVar;

public sealed partial class ICCVars
{
    /// <summary>
    /// Файл шаблонов ЦК в данных сервера.
    /// </summary>
    public static readonly CVarDef<string> CentComTemplatesFile =
        CVarDef.Create("imperial.centcom_templates_file", "/CentCom/templates.yml", CVar.SERVERONLY);

    /// <summary>
    /// Больше шаблонов ЦК сервер не хранит.
    /// </summary>
    public static readonly CVarDef<int> CentComTemplatesMax =
        CVarDef.Create("imperial.centcom_templates_max", 300, CVar.SERVERONLY);

    /// <summary>
    /// Наибольшая длина названия, отправителя и вписанного поля в шаблоне ЦК.
    /// </summary>
    public static readonly CVarDef<int> CentComTemplateMaxName =
        CVarDef.Create("imperial.centcom_template_max_name", 200, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Наибольшая длина текста шаблона ЦК.
    /// </summary>
    public static readonly CVarDef<int> CentComTemplateMaxText =
        CVarDef.Create("imperial.centcom_template_max_text", 20000, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// На сколько лет игровой год в документах ЦК впереди настоящего.
    /// </summary>
    public static readonly CVarDef<int> CentComYearOffset =
        CVarDef.Create("imperial.centcom_year_offset", 1000, CVar.SERVERONLY);

    /// <summary>
    /// Часовой пояс дат в документах ЦК, часов от UTC.
    /// </summary>
    public static readonly CVarDef<float> CentComUtcOffset =
        CVarDef.Create("imperial.centcom_utc_offset", 3f, CVar.SERVERONLY);

    /// <summary>
    /// Имя оператора ЦК, под которым администратор подписывает документы.
    /// </summary>
    public static readonly CVarDef<string> CentComOperatorName =
        CVarDef.Create("imperial.centcom_operator_name", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Фамилия оператора ЦК.
    /// </summary>
    public static readonly CVarDef<string> CentComOperatorSurname =
        CVarDef.Create("imperial.centcom_operator_surname", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Должность оператора ЦК; пусто — обычная.
    /// </summary>
    public static readonly CVarDef<string> CentComOperatorPosition =
        CVarDef.Create("imperial.centcom_operator_position", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Номер отдела оператора ЦК.
    /// </summary>
    public static readonly CVarDef<string> CentComOperatorDepartment =
        CVarDef.Create("imperial.centcom_operator_department", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);
}
