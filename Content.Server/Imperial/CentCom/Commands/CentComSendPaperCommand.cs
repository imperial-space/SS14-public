using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Server.Administration;
using Content.Server.Fax;
using Content.Server.Imperial.CentCom.Components;
using Content.Server.Station.Systems;
using Content.Server.StationRecords.Systems;
using Content.Shared.Administration;
using Content.Shared.Dataset;
using Content.Shared.Fax.Components;
using Content.Shared.Imperial.CentCom;
using Content.Shared.Paper;
using Content.Shared.Roles;
using Content.Shared.StationRecords;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Imperial.CentCom.Commands;

/// <summary>
/// centcomsendpaper &lt;шаблон&gt; &lt;факс&gt; [оператор] [решение] [печать] [цвет-печати] [смещение-года]
/// [часовой-пояс] [должность-капитана] [имена] [фамилии] [шаблон-номера] — документ ЦК на факс.
/// Номер станции, дата, оператор ЦК и капитан подставляются сами. «-» или пропуск — значение по умолчанию.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class CentComSendPaperCommand : LocalizedEntityCommands
{
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly FaxSystem _fax = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly StationRecordsSystem _records = default!;

    private const string Default = "-";

    private const int ArgTemplate = 0;
    private const int ArgFax = 1;
    private const int ArgOperator = 2;
    private const int ArgDecision = 3;
    private const int ArgStampState = 4;
    private const int ArgStampColor = 5;
    private const int ArgYearOffset = 6;
    private const int ArgUtcOffset = 7;
    private const int ArgCaptainJob = 8;
    private const int ArgFirstNames = 9;
    private const int ArgSurnames = 10;
    private const int ArgStationCode = 11;
    private const int MaxArgs = 12;

    private const string DefaultStampState = "paper_stamp-centcom";
    private const string DefaultStampColor = "#BB3232";

    /// <summary>Внутриигровой год идёт на тысячу лет впереди реального.</summary>
    private const int DefaultYearOffset = 1000;

    /// <summary>Даты в документах — по московскому времени.</summary>
    private const double DefaultUtcOffsetHours = 3;

    private const string DefaultCaptainJob = "Captain";
    private const string DefaultFirstNames = "CentComOperatorFirstNames";
    private const string DefaultSurnames = "CentComOperatorSurnames";
    private const string DefaultStationCodePattern = @"[A-Z]{2}-\d{3}";

    public override string Command => "centcomsendpaper";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        switch (args.Length - 1)
        {
            case ArgTemplate:
            {
                var options = _prototype.EnumeratePrototypes<CentComPaperPrototype>()
                    .Select(p => new CompletionOption(p.ID, Loc.GetString(p.Name)))
                    .OrderBy(o => o.Value, StringComparer.Ordinal);
                return CompletionResult.FromHintOptions(options, Loc.GetString("cmd-centcomsendpaper-hint-template"));
            }
            case ArgFax:
            {
                var names = new HashSet<string>();
                var query = EntityManager.EntityQueryEnumerator<FaxMachineComponent>();
                while (query.MoveNext(out var fax))
                {
                    names.Add(fax.FaxName);
                }
                return CompletionResult.FromHintOptions(names.Order(StringComparer.Ordinal), Loc.GetString("cmd-centcomsendpaper-hint-fax"));
            }
            case ArgOperator:
                return Hint("cmd-centcomsendpaper-hint-operator");
            case ArgDecision:
                return Hint("cmd-centcomsendpaper-hint-decision");
            case ArgStampState:
                return Hint("cmd-centcomsendpaper-hint-stamp-state", DefaultStampState);
            case ArgStampColor:
                return Hint("cmd-centcomsendpaper-hint-stamp-color", DefaultStampColor);
            case ArgYearOffset:
                return Hint("cmd-centcomsendpaper-hint-year-offset", DefaultYearOffset.ToString(CultureInfo.InvariantCulture));
            case ArgUtcOffset:
                return Hint("cmd-centcomsendpaper-hint-utc-offset", DefaultUtcOffsetHours.ToString(CultureInfo.InvariantCulture));
            case ArgCaptainJob:
                return HintPrototypes<JobPrototype>("cmd-centcomsendpaper-hint-captain-job", DefaultCaptainJob);
            case ArgFirstNames:
                return HintPrototypes<LocalizedDatasetPrototype>("cmd-centcomsendpaper-hint-first-names", DefaultFirstNames);
            case ArgSurnames:
                return HintPrototypes<LocalizedDatasetPrototype>("cmd-centcomsendpaper-hint-surnames", DefaultSurnames);
            case ArgStationCode:
                return Hint("cmd-centcom-hint-station-code", DefaultStationCodePattern);
            default:
                return CompletionResult.Empty;
        }
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 2 or > MaxArgs)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (!_prototype.TryIndex<CentComPaperPrototype>(args[ArgTemplate], out var proto))
        {
            shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-template", ("template", args[ArgTemplate])));
            return;
        }

        var faxQuery = args[ArgFax];
        var operatorName = Arg(args, ArgOperator);
        var decision = Arg(args, ArgDecision);
        var stampState = Arg(args, ArgStampState) ?? DefaultStampState;

        if (proto.RequiresDecision && string.IsNullOrWhiteSpace(decision))
        {
            shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-decision"));
            return;
        }

        var stampColorText = Arg(args, ArgStampColor) ?? DefaultStampColor;
        if (!Color.TryParse(stampColorText, out var stampColor))
        {
            shell.WriteError(Loc.GetString("cmd-centcom-error-color", ("color", stampColorText)));
            return;
        }

        var yearOffsetText = Arg(args, ArgYearOffset);
        var yearOffset = DefaultYearOffset;
        if (yearOffsetText != null && !int.TryParse(yearOffsetText, NumberStyles.Integer, CultureInfo.InvariantCulture, out yearOffset))
        {
            shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-number", ("value", yearOffsetText)));
            return;
        }

        var utcOffsetText = Arg(args, ArgUtcOffset);
        var utcOffsetHours = DefaultUtcOffsetHours;
        if (utcOffsetText != null &&
            (!double.TryParse(utcOffsetText, NumberStyles.Float, CultureInfo.InvariantCulture, out utcOffsetHours) ||
             Math.Abs(utcOffsetHours) > 14))
        {
            shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-number", ("value", utcOffsetText)));
            return;
        }

        var captainJob = Arg(args, ArgCaptainJob) ?? DefaultCaptainJob;
        if (!_prototype.HasIndex<JobPrototype>(captainJob))
        {
            shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-prototype", ("id", captainJob)));
            return;
        }

        var firstNamesId = Arg(args, ArgFirstNames) ?? DefaultFirstNames;
        if (!_prototype.TryIndex<LocalizedDatasetPrototype>(firstNamesId, out var firstNames) || firstNames.Values.Count == 0)
        {
            shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-prototype", ("id", firstNamesId)));
            return;
        }

        var surnamesId = Arg(args, ArgSurnames) ?? DefaultSurnames;
        if (!_prototype.TryIndex<LocalizedDatasetPrototype>(surnamesId, out var surnames) || surnames.Values.Count == 0)
        {
            shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-prototype", ("id", surnamesId)));
            return;
        }

        var pattern = Arg(args, ArgStationCode) ?? DefaultStationCodePattern;
        Regex codeRegex;
        try
        {
            codeRegex = new Regex(pattern);
        }
        catch (ArgumentException)
        {
            shell.WriteError(Loc.GetString("cmd-centcom-error-station-code", ("pattern", pattern)));
            return;
        }

        Entity<FaxMachineComponent>? found = null;
        var query = EntityManager.EntityQueryEnumerator<FaxMachineComponent>();
        while (query.MoveNext(out var uid, out var fax))
        {
            if (!fax.FaxName.Contains(faxQuery, StringComparison.OrdinalIgnoreCase))
                continue;

            if (found != null)
            {
                shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-multiple-faxes", ("query", faxQuery)));
                return;
            }

            found = (uid, fax);
        }

        if (found is not { } target)
        {
            shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-fax-not-found", ("query", faxQuery)));
            return;
        }

        if (_station.GetOwningStation(target) is not { } station)
        {
            shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-no-station", ("query", faxQuery)));
            return;
        }

        var content = Loc.GetString(proto.Content,
            ("station", GetStationCode(station, codeRegex)),
            ("date", GetDate(yearOffset, TimeSpan.FromHours(utcOffsetHours))),
            ("operator", GetOperator(station, operatorName, firstNames, surnames)),
            ("captain", GetCaptainName(station, captainJob)),
            ("decision", decision ?? string.Empty));

        var stamps = new List<StampDisplayInfo>
        {
            new() { StampedName = Loc.GetString("stamp-component-stamped-name-centcom"), StampedColor = stampColor },
        };
        var printout = new FaxPrintout(content, Loc.GetString(proto.Name), stampState: stampState, stampedBy: stamps);
        _fax.Receive(target, printout, null, target.Comp);
        shell.WriteLine(Loc.GetString("shell-command-success"));
    }

    /// <summary>Необязательный аргумент: <c>null</c>, если его нет или вместо него «-».</summary>
    private static string? Arg(string[] args, int index)
    {
        return args.Length > index && args[index] != Default ? args[index] : null;
    }

    private CompletionResult Hint(string key, string? defaultValue = null)
    {
        var hint = Loc.GetString(key, ("default", defaultValue ?? string.Empty));
        return defaultValue == null
            ? CompletionResult.FromHint(hint)
            : CompletionResult.FromHintOptions(new[] { Default, defaultValue }, hint);
    }

    private CompletionResult HintPrototypes<T>(string key, string defaultValue) where T : class, IPrototype
    {
        var options = CompletionHelper.PrototypeIDs<T>(proto: _prototype)
            .Prepend(new CompletionOption(Default));
        return CompletionResult.FromHintOptions(options, Loc.GetString(key, ("default", defaultValue)));
    }

    /// <summary>Код вида «AB-123» из названия станции; если его нет — название целиком.</summary>
    private string GetStationCode(EntityUid station, Regex codeRegex)
    {
        var name = EntityManager.GetComponent<MetaDataComponent>(station).EntityName;
        var match = codeRegex.Match(name);
        return match.Success ? match.Value : name;
    }

    private static string GetDate(int yearOffset, TimeSpan utcOffset)
    {
        var now = DateTime.UtcNow + utcOffset;
        return $"{now.Year + yearOffset}/{now.Month:D2}/{now.Day:D2}";
    }

    /// <summary>
    /// Оператор ЦК закрепляется за станцией на весь раунд: заданное имя запоминается,
    /// без имени берётся прежнее или придумывается новое из наборов имён и фамилий.
    /// </summary>
    private string GetOperator(EntityUid station, string? requested,
        LocalizedDatasetPrototype firstNames, LocalizedDatasetPrototype surnames)
    {
        var comp = EntityManager.EnsureComponent<CentComOperatorComponent>(station);
        if (!string.IsNullOrWhiteSpace(requested))
            comp.Name = requested;

        if (comp.Name != null)
            return comp.Name;

        comp.Name = Loc.GetString("centcom-operator-name",
            ("surname", Loc.GetString(_random.Pick(surnames.Values))),
            ("name", Loc.GetString(_random.Pick(firstNames.Values))));
        return comp.Name;
    }

    private string GetCaptainName(EntityUid station, string captainJob)
    {
        var captain = _records.GetRecordsOfType<GeneralStationRecord>(station)
            .Select(r => r.Item2)
            .FirstOrDefault(r => r.JobPrototype == captainJob);

        return captain?.Name ?? Loc.GetString("centcom-acting-captain");
    }
}
