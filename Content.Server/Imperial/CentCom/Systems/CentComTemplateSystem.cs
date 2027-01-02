using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server.Fax;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Server.StationRecords.Systems;
using Content.Shared.Database;
using Content.Shared.Fax.Components;
using Content.Shared.Imperial.CentCom;
using Content.Shared.Imperial.CentCom.Types;
using Content.Shared.Imperial.ICCVar;
using Content.Shared.Paper;
using Content.Shared.StationRecords;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Imperial.CentCom.Systems;

/// <summary>
/// Шаблоны ЦК: общий для администраторов список в файле сервера, значения полей автозаполнения и отправка.
/// </summary>
public sealed partial class CentComTemplateSystem : SharedCentComTemplateSystem
{
    [Dependency] private readonly IAdminLogManager _adminLog = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IResourceManager _resources = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly FaxSystem _fax = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly StationRecordsSystem _records = default!;
    [Dependency] private readonly StationSystem _station = default!;

    /// <summary>Список изменился: открытым окнам пора обновиться.</summary>
    public event Action? TemplatesChanged;

    #region API

    /// <summary>
    /// Сохранить шаблон: с номером 0 — новый, иначе поверх прежнего. Текст ошибки — если не вышло.
    /// </summary>
    public bool TrySave(CentComTemplate template, ICommonSession admin, out int id, [NotNullWhen(false)] out string? error)
    {
        id = 0;
        if (!Validate(template, out error))
            return false;

        var templates = GetTemplates().ToList();
        var index = templates.FindIndex(t => t.Id == template.Id);
        if (index < 0 && templates.Count >= _cfg.GetCVar(ICCVars.CentComTemplatesMax))
        {
            error = Loc.GetString("centcom-templates-error-too-many");
            return false;
        }

        if (index >= 0 && templates[index].Revision != template.Revision)
        {
            error = Loc.GetString("centcom-templates-error-changed", ("name", templates[index].EditedBy));
            return false;
        }

        var saved = CopyTemplate(template);
        saved.EditedBy = admin.Name;
        saved.Revision++;
        if (index >= 0)
        {
            templates[index] = saved;
        }
        else
        {
            saved.Id = templates.Select(t => t.Id).DefaultIfEmpty().Max() + 1;
            templates.Add(saved);
        }

        if (!TryWrite(templates))
        {
            error = Loc.GetString("centcom-templates-error-file");
            return false;
        }

        id = saved.Id;
        _adminLog.Add(LogType.AdminCommands, LogImpact.Medium, $"{admin:player} saved CentCom template {saved.Id} \"{saved.Name}\": {saved.Text}");
        TemplatesChanged?.Invoke();
        return true;
    }

    public bool TryDelete(int id, ICommonSession admin, [NotNullWhen(false)] out string? error)
    {
        error = null;
        var templates = GetTemplates().ToList();
        var index = templates.FindIndex(t => t.Id == id);
        if (index < 0)
        {
            error = Loc.GetString("centcom-templates-error-missing");
            return false;
        }

        var deleted = templates[index];
        templates.RemoveAt(index);
        if (!TryWrite(templates))
        {
            error = Loc.GetString("centcom-templates-error-file");
            return false;
        }

        // Текст — в журнал: случайно удалённый шаблон можно вернуть оттуда.
        _adminLog.Add(LogType.AdminCommands, LogImpact.Medium, $"{admin:player} deleted CentCom template {deleted.Id} \"{deleted.Name}\": {deleted.Text}");
        TemplatesChanged?.Invoke();
        return true;
    }

    /// <summary>Заполнить поля и отправить оповещение или документ на факс.</summary>
    public bool TrySend(
        CentComTemplate template,
        EntityUid? station,
        EntityUid? fax,
        IReadOnlyDictionary<string, string> values,
        ICommonSession admin,
        [NotNullWhen(false)] out string? error)
    {
        if (!Validate(template, out error))
            return false;

        var maxValue = _cfg.GetCVar(ICCVars.CentComTemplateMaxName);
        if (values.Values.Any(v => v.Length > maxValue))
        {
            error = Loc.GetString("centcom-templates-error-long-field", ("max", maxValue));
            return false;
        }

        FaxMachineComponent? faxComp = null;
        if (template.Kind == CentComTemplateKind.Paper)
        {
            if (!TryComp(fax, out faxComp))
            {
                error = Loc.GetString("centcom-templates-error-fax");
                return false;
            }

            station = _station.GetOwningStation(fax.Value) ?? station;
        }

        // Пока окно было открыто, станцию могли удалить.
        if (station is { } uid && !_station.GetStations().Contains(uid))
            station = null;

        if (!TryFill(template, station, faxComp, values, out var text, out error))
            return false;

        if (faxComp != null && fax != null)
            SendPaper(template, text, (fax.Value, faxComp));
        else
            _chat.DispatchGlobalAnnouncement(text, template.Sender.Length > 0 ? template.Sender : null, colorOverride: template.Color);

        var target = faxComp?.FaxName ?? "all";
        _adminLog.Add(LogType.AdminCommands, LogImpact.Medium, $"{admin:player} sent CentCom template \"{template.Name}\" to {target}: {text}");
        return true;
    }

    /// <summary>Станции со значениями полей. Без станций — одна запись, чтобы даты работали и в пустом раунде.</summary>
    public List<CentComStationEntry> GetStationEntries()
    {
        var entries = _station.GetStations()
            .Select(s => new CentComStationEntry { Station = GetNetEntity(s), Name = Name(s), Values = GetValues(s) })
            .ToList();

        if (entries.Count == 0)
            entries.Add(new CentComStationEntry { Name = Loc.GetString("centcom-templates-no-station"), Values = GetValues(null) });

        return entries;
    }

    public List<CentComFaxEntry> GetFaxEntries()
    {
        var entries = new List<CentComFaxEntry>();
        var query = EntityQueryEnumerator<FaxMachineComponent>();
        while (query.MoveNext(out var uid, out var fax))
        {
            entries.Add(new CentComFaxEntry
            {
                Fax = GetNetEntity(uid),
                Name = fax.FaxName,
                Station = GetNetEntity(_station.GetOwningStation(uid)),
            });
        }

        return entries.OrderBy(e => e.Name, StringComparer.CurrentCulture).ToList();
    }

    #endregion

    private bool Validate(CentComTemplate template, [NotNullWhen(false)] out string? error)
    {
        var maxName = _cfg.GetCVar(ICCVars.CentComTemplateMaxName);
        var maxText = _cfg.GetCVar(ICCVars.CentComTemplateMaxText);

        error = null;
        if (string.IsNullOrWhiteSpace(template.Name) || string.IsNullOrWhiteSpace(template.Text))
            error = Loc.GetString("centcom-templates-error-empty");
        else if (template.Name.Length > maxName || template.Section.Length > maxName ||
                 template.Sender.Length > maxName || template.StampState.Length > maxName)
            error = Loc.GetString("centcom-templates-error-long-name", ("max", maxName));
        else if (template.Text.Length > maxText)
            error = Loc.GetString("centcom-templates-error-long-text", ("max", maxText));

        return error == null;
    }

    private bool TryFill(
        CentComTemplate template,
        EntityUid? station,
        FaxMachineComponent? fax,
        IReadOnlyDictionary<string, string> manual,
        out string text,
        [NotNullWhen(false)] out string? error)
    {
        var values = GetValues(station, fax);
        var missing = new List<string>();

        text = Fill(template.Text,
            (key, token) =>
            {
                var value = values.GetValueOrDefault(key) ?? manual.GetValueOrDefault(key);
                if (string.IsNullOrWhiteSpace(value))
                {
                    missing.Add(GetKeyName(key));
                    return token;
                }

                // В документе работает разметка: скобка в чужом имени не должна её сломать.
                return template.Kind == CentComTemplateKind.Paper ? FormattedMessage.EscapeText(value) : value;
            });

        error = missing.Count == 0
            ? null
            : Loc.GetString("centcom-templates-error-unfilled", ("fields", string.Join(", ", missing.Distinct())));
        return error == null;
    }

    private void SendPaper(CentComTemplate template, string text, Entity<FaxMachineComponent> fax)
    {
        var stamps = new List<StampDisplayInfo>();
        if (template.StampState.Length > 0)
        {
            stamps.Add(new StampDisplayInfo
            {
                StampedName = template.Sender.Length > 0 ? template.Sender : Loc.GetString("stamp-component-stamped-name-centcom"),
                StampedColor = template.Color,
            });
        }

        var stampState = template.StampState.Length > 0 ? template.StampState : null;
        var printout = new FaxPrintout(text, template.Name, stampState: stampState, stampedBy: stamps, locked: template.Locked);
        _fax.Receive(fax, printout, null, fax.Comp);
    }

    /// <summary>Значения полей, которые знает сервер. Данные оператора вписывает администратор.</summary>
    private Dictionary<string, string> GetValues(EntityUid? station, FaxMachineComponent? fax = null)
    {
        var now = DateTime.UtcNow.AddHours(_cfg.GetCVar(ICCVars.CentComUtcOffset));
        var year = now.Year + _cfg.GetCVar(ICCVars.CentComYearOffset);
        var values = new Dictionary<string, string>();

        foreach (var field in GetFields())
        {
            var value = field.Source switch
            {
                CentComFieldSource.StationCode when station != null => GetStationCode(Name(station.Value), field.Pattern),
                CentComFieldSource.StationName when station != null => Name(station.Value),
                CentComFieldSource.CrewName when station != null => GetCrewName(station.Value, field),
                CentComFieldSource.Fax => fax?.FaxName,
                CentComFieldSource.Date => $"{year}/{now:MM}/{now:dd}",
                CentComFieldSource.Time => now.ToString("HH:mm", CultureInfo.InvariantCulture),
                CentComFieldSource.ShiftTime => _ticker.RoundDuration().ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture),
                _ => null,
            };

            // Запасное значение для данных оператора ставит клиент: иначе оно вытеснило бы вписанное.
            if (string.IsNullOrWhiteSpace(value) && station != null &&
                field.Source == CentComFieldSource.CrewName && field.Fallback is { } fallback)
                value = Loc.GetString(fallback);

            if (!string.IsNullOrWhiteSpace(value))
                values[field.ID] = value;
        }

        return values;
    }

    /// <summary>Номер вида «AB-123» из названия станции; если его нет — название целиком.</summary>
    private static string GetStationCode(string name, string? pattern)
    {
        if (pattern == null)
            return name;

        var match = new Regex(pattern).Match(name);
        return match.Success ? match.Value : name;
    }

    private string? GetCrewName(EntityUid station, CentComFieldPrototype field)
    {
        if (field.Job is not { } job)
            return null;

        return _records.GetRecordsOfType<GeneralStationRecord>(station)
            .Select(r => r.Item2)
            .FirstOrDefault(r => r.JobPrototype == job.Id)
            ?.Name;
    }
}
