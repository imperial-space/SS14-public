using System.Linq;
using Content.Server.Administration;
using Content.Server.Imperial.CentCom.Systems;
using Content.Shared.Administration;
using Content.Shared.Imperial.CentCom;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.CentCom.Commands;

/// <summary>centcomannounce &lt;шаблон&gt; — оповещение ЦК по шаблону с номером станции.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class CentComAnnounceCommand : LocalizedEntityCommands
{
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly CentComSystem _centCom = default!;

    public override string Command => "centcomannounce";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length != 1)
            return CompletionResult.Empty;

        var options = _prototype.EnumeratePrototypes<CentComAnnouncePrototype>()
            .Select(p => new CompletionOption(p.ID, Loc.GetString(p.Desc)))
            .OrderBy(o => o.Value, StringComparer.Ordinal);
        return CompletionResult.FromHintOptions(options, Loc.GetString("cmd-centcomannounce-hint-template"));
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (!_prototype.TryIndex<CentComAnnouncePrototype>(args[0], out var proto))
        {
            shell.WriteError(Loc.GetString("cmd-centcomannounce-error-template", ("template", args[0])));
            return;
        }

        if (!_centCom.Announce(proto))
        {
            shell.WriteError(Loc.GetString("cmd-centcomannounce-error-no-station"));
            return;
        }

        shell.WriteLine(Loc.GetString("shell-command-success"));
    }
}
