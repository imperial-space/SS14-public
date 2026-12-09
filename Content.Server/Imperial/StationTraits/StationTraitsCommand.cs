using System.Linq;
using Content.Server.Administration;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Content.Shared.GameTicking;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.StationTraits;

/// <summary>
/// Панель особенностей станции TG (admin_panel.dm) консольной командой:
/// stationtraits list — выбранные на смену и все доступные;
/// stationtraits add|remove &lt;id&gt; — добавить или снять особенность сейчас;
/// stationtraits future &lt;id...&gt; | clear — особенности на следующую смену (случайные тогда не выпадают);
/// stationtraits roll — перевыбрать в лобби; stationtraits report — отправить отчёт ЦК ещё раз.
/// </summary>
[AdminCommand(AdminFlags.Fun)]
public sealed class StationTraitsCommand : LocalizedCommands
{
    [Dependency] private readonly IEntityManager _entities = default!;

    public override string Command => "stationtraits";
    public override string Description => Loc.GetString("cmd-stationtraits-desc");
    public override string Help => Loc.GetString("cmd-stationtraits-help");

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
            return CompletionResult.FromHintOptions(new[] { "list", "add", "remove", "future", "roll", "report" }, "<list|add|remove|future|roll|report>");
        if (args[0] is "add" or "remove" or "future")
        {
            var ids = _entities.System<ImperialStationTraitSystem>().AllTraits().Select(t => t.Proto.ID).Order();
            return CompletionResult.FromHintOptions(args[0] == "future" ? ids.Append("clear") : ids, "<id>");
        }
        return CompletionResult.Empty;
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        var traits = _entities.System<ImperialStationTraitSystem>();
        var ticker = _entities.System<GameTicker>();
        switch (args[0])
        {
            case "list":
                shell.WriteLine(Loc.GetString("cmd-stationtraits-active"));
                foreach (var trait in traits.ActiveTraits())
                {
                    var id = _entities.GetComponent<MetaDataComponent>(trait).EntityPrototype?.ID;
                    shell.WriteLine($"  {id} — {Loc.GetString(trait.Comp.Name)} ({trait.Comp.Type})");
                }
                if (traits.Future.Count > 0)
                    shell.WriteLine(Loc.GetString("cmd-stationtraits-future", ("traits", string.Join(", ", traits.Future))));
                shell.WriteLine(Loc.GetString("cmd-stationtraits-all"));
                foreach (var (proto, trait) in traits.AllTraits().OrderBy(t => t.Trait.Type).ThenBy(t => t.Proto.ID))
                    shell.WriteLine($"  {proto.ID} — {Loc.GetString(trait.Name)} ({trait.Type}, вес {trait.Weight}, цена {trait.Cost})");
                return;
            case "add" when args.Length == 2:
                shell.WriteLine(traits.Add(args[1])
                    ? Loc.GetString("cmd-stationtraits-added", ("id", args[1]))
                    : Loc.GetString("cmd-stationtraits-add-failed", ("id", args[1])));
                return;
            case "remove" when args.Length == 2:
                if (traits.Remove(args[1], out var forbidden))
                    shell.WriteLine(Loc.GetString("cmd-stationtraits-removed", ("id", args[1])));
                else
                    shell.WriteError(Loc.GetString(forbidden ? "cmd-stationtraits-cant-revert" : "cmd-stationtraits-not-active", ("id", args[1])));
                return;
            case "future" when args.Length >= 2:
                traits.SetFuture(args[1] == "clear" ? Array.Empty<EntProtoId>() : args.Skip(1).Select(a => new EntProtoId(a)));
                shell.WriteLine(Loc.GetString("cmd-stationtraits-future", ("traits", string.Join(", ", traits.Future))));
                return;
            case "roll":
                if (ticker.RunLevel != GameRunLevel.PreRoundLobby)
                {
                    shell.WriteError(Loc.GetString("cmd-stationtraits-lobby-only"));
                    return;
                }
                traits.Roll();
                shell.WriteLine(Loc.GetString("cmd-stationtraits-rolled"));
                return;
            case "report":
                traits.SendReport();
                return;
        }
        shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
    }
}
