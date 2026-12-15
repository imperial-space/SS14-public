using System.Linq;
using System.Text.RegularExpressions;
using Content.Server.Administration;
using Content.Server.Chat.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Administration;
using Content.Shared.Imperial.CentCom;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.CentCom.Commands;

/// <summary>
/// centcomannounce &lt;шаблон&gt; [цвет|-] [шаблон-номера|-] — оповещение ЦК по шаблону с номером станции.
/// Номер берётся у первой станции раунда. «-» или пропуск — значение по умолчанию.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class CentComAnnounceCommand : LocalizedEntityCommands
{
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly StationSystem _station = default!;

    private const string Default = "-";
    private const string DefaultColor = "#FFD700";
    private const string DefaultStationCodePattern = @"[A-Z]{2}-\d{3}";

    public override string Command => "centcomannounce";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        switch (args.Length)
        {
            case 1:
            {
                var options = _prototype.EnumeratePrototypes<CentComAnnouncePrototype>()
                    .Select(p => new CompletionOption(p.ID, Loc.GetString(p.Desc)))
                    .OrderBy(o => o.Value, StringComparer.Ordinal);
                return CompletionResult.FromHintOptions(options, Loc.GetString("cmd-centcomannounce-hint-template"));
            }
            case 2:
                return CompletionResult.FromHintOptions(new[] { Default, DefaultColor },
                    Loc.GetString("cmd-centcomannounce-hint-color", ("default", DefaultColor)));
            case 3:
                return CompletionResult.FromHintOptions(new[] { Default, DefaultStationCodePattern },
                    Loc.GetString("cmd-centcom-hint-station-code", ("default", DefaultStationCodePattern)));
            default:
                return CompletionResult.Empty;
        }
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 3)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (!_prototype.TryIndex<CentComAnnouncePrototype>(args[0], out var proto))
        {
            shell.WriteError(Loc.GetString("cmd-centcomannounce-error-template", ("template", args[0])));
            return;
        }

        var colorText = Arg(args, 1) ?? DefaultColor;
        if (!Color.TryParse(colorText, out var color))
        {
            shell.WriteError(Loc.GetString("cmd-centcom-error-color", ("color", colorText)));
            return;
        }

        var pattern = Arg(args, 2) ?? DefaultStationCodePattern;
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

        var stations = _station.GetStations();
        if (stations.Count == 0)
        {
            shell.WriteError(Loc.GetString("cmd-centcomannounce-error-no-station"));
            return;
        }

        var message = Loc.GetString(proto.Message, ("station", GetStationCode(stations[0], codeRegex)));
        _chat.DispatchGlobalAnnouncement(message, colorOverride: color);
        shell.WriteLine(Loc.GetString("shell-command-success"));
    }

    /// <summary>Необязательный аргумент: <c>null</c>, если его нет или вместо него «-».</summary>
    private static string? Arg(string[] args, int index)
    {
        return args.Length > index && args[index] != Default ? args[index] : null;
    }

    /// <summary>Код вида «AB-123» из названия станции; если его нет — название целиком.</summary>
    private string GetStationCode(EntityUid station, Regex codeRegex)
    {
        var name = EntityManager.GetComponent<MetaDataComponent>(station).EntityName;
        var match = codeRegex.Match(name);
        return match.Success ? match.Value : name;
    }
}
