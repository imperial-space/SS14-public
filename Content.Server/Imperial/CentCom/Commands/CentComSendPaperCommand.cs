using System.Linq;
using Content.Server.Administration;
using Content.Server.Imperial.CentCom.Systems;
using Content.Shared.Administration;
using Content.Shared.Fax.Components;
using Content.Shared.Imperial.CentCom;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.CentCom.Commands;

/// <summary>
/// centcomsendpaper &lt;шаблон&gt; &lt;факс&gt; [оператор|-] [решение…] — документ ЦК на факс.
/// Решение — весь остаток строки, можно в несколько слов.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class CentComSendPaperCommand : LocalizedEntityCommands
{
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly CentComSystem _centCom = default!;

    /// <summary>Пропустить имя оператора: оставить прежнее или придумать.</summary>
    private const string SkipOperator = "-";

    public override string Command => "centcomsendpaper";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        switch (args.Length)
        {
            case 1:
            {
                var options = _prototype.EnumeratePrototypes<CentComPaperPrototype>()
                    .Select(p => new CompletionOption(p.ID, Loc.GetString(p.Name)))
                    .OrderBy(o => o.Value, StringComparer.Ordinal);
                return CompletionResult.FromHintOptions(options, Loc.GetString("cmd-centcomsendpaper-hint-template"));
            }
            case 2:
            {
                var names = new HashSet<string>();
                var query = EntityManager.EntityQueryEnumerator<FaxMachineComponent>();
                while (query.MoveNext(out var fax))
                {
                    names.Add(fax.FaxName);
                }
                return CompletionResult.FromHintOptions(names.Order(StringComparer.Ordinal), Loc.GetString("cmd-centcomsendpaper-hint-fax"));
            }
            case 3:
                return CompletionResult.FromHint(Loc.GetString("cmd-centcomsendpaper-hint-operator"));
            default:
                return CompletionResult.FromHint(Loc.GetString("cmd-centcomsendpaper-hint-decision"));
        }
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 2)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (!_prototype.TryIndex<CentComPaperPrototype>(args[0], out var proto))
        {
            shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-template", ("template", args[0])));
            return;
        }

        var faxQuery = args[1];
        var operatorName = args.Length >= 3 && args[2] != SkipOperator ? args[2] : null;
        var decision = args.Length >= 4 ? string.Join(' ', args.Skip(3)) : null;

        var result = _centCom.SendPaper(proto, faxQuery, operatorName, decision);
        switch (result)
        {
            case CentComSendPaperResult.Success:
                shell.WriteLine(Loc.GetString("shell-command-success"));
                break;
            case CentComSendPaperResult.FaxNotFound:
                shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-fax-not-found", ("query", faxQuery)));
                break;
            case CentComSendPaperResult.MultipleFaxesFound:
                shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-multiple-faxes", ("query", faxQuery)));
                break;
            case CentComSendPaperResult.NoStation:
                shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-no-station", ("query", faxQuery)));
                break;
            case CentComSendPaperResult.DecisionRequired:
                shell.WriteError(Loc.GetString("cmd-centcomsendpaper-error-decision"));
                break;
        }
    }
}
