using System.Linq;
using System.Text.RegularExpressions;
using Content.Server.Chat.Systems;
using Content.Server.Fax;
using Content.Server.Imperial.CentCom.Components;
using Content.Server.Station.Systems;
using Content.Server.StationRecords.Systems;
using Content.Shared.Dataset;
using Content.Shared.Fax.Components;
using Content.Shared.Imperial.CentCom;
using Content.Shared.Paper;
using Content.Shared.Roles;
using Content.Shared.StationRecords;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Imperial.CentCom.Systems;

/// <summary>
/// Шаблонные оповещения и документы Центрального Командования: подставляет номер станции, дату,
/// оператора ЦК и капитана, отправляет оповещение всем или документ на факс.
/// </summary>
public sealed class CentComSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly FaxSystem _fax = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly StationRecordsSystem _records = default!;

    private static readonly Regex StationCodeRegex = new(@"[A-Z]{2}-\d{3}", RegexOptions.Compiled);

    private static readonly ProtoId<JobPrototype> CaptainJob = "Captain";
    private static readonly ProtoId<LocalizedDatasetPrototype> OperatorFirstNames = "CentComOperatorFirstNames";
    private static readonly ProtoId<LocalizedDatasetPrototype> OperatorSurnames = "CentComOperatorSurnames";

    /// <summary>Внутриигровой год идёт на тысячу лет впереди реального.</summary>
    private const int YearOffset = 1000;

    /// <summary>Даты в документах — по московскому времени.</summary>
    private static readonly TimeSpan DateUtcOffset = TimeSpan.FromHours(3);

    private const string StampState = "paper_stamp-centcom";
    private static readonly Color StampColor = Color.FromHex("#BB3232");
    private static readonly Color AnnounceColor = Color.Gold;

    #region Публичный API

    /// <summary>Оповещение всем станциям от ЦК. Номер берётся у первой станции раунда.</summary>
    public bool Announce(CentComAnnouncePrototype proto)
    {
        var stations = _station.GetStations();
        if (stations.Count == 0)
            return false;

        var message = Loc.GetString(proto.Message, ("station", GetStationCode(stations[0])));
        _chat.DispatchGlobalAnnouncement(message, colorOverride: AnnounceColor);
        return true;
    }

    /// <summary>Документ на единственный факс, название которого содержит <paramref name="faxQuery"/>.</summary>
    public CentComSendPaperResult SendPaper(CentComPaperPrototype proto, string faxQuery, string? operatorName, string? decision)
    {
        if (proto.RequiresDecision && string.IsNullOrWhiteSpace(decision))
            return CentComSendPaperResult.DecisionRequired;

        Entity<FaxMachineComponent>? found = null;
        var query = EntityQueryEnumerator<FaxMachineComponent>();
        while (query.MoveNext(out var uid, out var fax))
        {
            if (!fax.FaxName.Contains(faxQuery, StringComparison.OrdinalIgnoreCase))
                continue;
            if (found != null)
                return CentComSendPaperResult.MultipleFaxesFound;
            found = (uid, fax);
        }

        if (found is not { } target)
            return CentComSendPaperResult.FaxNotFound;

        if (_station.GetOwningStation(target) is not { } station)
            return CentComSendPaperResult.NoStation;

        var content = Loc.GetString(proto.Content,
            ("station", GetStationCode(station)),
            ("date", GetDate()),
            ("operator", GetOperator(station, operatorName)),
            ("captain", GetCaptainName(station)),
            ("decision", decision ?? string.Empty));

        var stamps = new List<StampDisplayInfo>
        {
            new() { StampedName = Loc.GetString("stamp-component-stamped-name-centcom"), StampedColor = StampColor },
        };
        var printout = new FaxPrintout(content, Loc.GetString(proto.Name), stampState: StampState, stampedBy: stamps);
        _fax.Receive(target, printout, null, target.Comp);
        return CentComSendPaperResult.Success;
    }

    #endregion

    /// <summary>Код вида «AB-123» из названия станции; если его нет — название целиком.</summary>
    private string GetStationCode(EntityUid station)
    {
        var name = MetaData(station).EntityName;
        var match = StationCodeRegex.Match(name);
        return match.Success ? match.Value : name;
    }

    private static string GetDate()
    {
        var now = DateTime.UtcNow + DateUtcOffset;
        return $"{now.Year + YearOffset}/{now.Month:D2}/{now.Day:D2}";
    }

    /// <summary>
    /// Оператор ЦК закрепляется за станцией на весь раунд: заданное имя запоминается,
    /// без имени берётся прежнее или придумывается новое.
    /// </summary>
    private string GetOperator(EntityUid station, string? requested)
    {
        var comp = EnsureComp<CentComOperatorComponent>(station);
        if (!string.IsNullOrWhiteSpace(requested))
            comp.Name = requested;

        if (comp.Name != null)
            return comp.Name;

        var surnames = _prototype.Index(OperatorSurnames);
        var firstNames = _prototype.Index(OperatorFirstNames);
        comp.Name = Loc.GetString("centcom-operator-name",
            ("surname", Loc.GetString(_random.Pick(surnames.Values))),
            ("name", Loc.GetString(_random.Pick(firstNames.Values))));
        return comp.Name;
    }

    private string GetCaptainName(EntityUid station)
    {
        var captain = _records.GetRecordsOfType<GeneralStationRecord>(station)
            .Select(r => r.Item2)
            .FirstOrDefault(r => r.JobPrototype == CaptainJob.Id);

        return captain?.Name ?? Loc.GetString("centcom-acting-captain");
    }
}
