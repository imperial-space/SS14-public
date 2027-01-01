using System.Linq;
using Content.Server.Administration;
using Content.Server.EUI;
using Content.Server.Imperial.CentCom.UI;
using Content.Shared.Administration;
using Content.Shared.Imperial.CentCom.Types;
using Robust.Shared.Console;

namespace Content.Server.Imperial.CentCom.Commands;

/// <summary>centcomtemplates [Announcement|Paper] — окно шаблонов ЦК.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class CentComTemplatesCommand : LocalizedEntityCommands
{
    [Dependency] private readonly EuiManager _eui = default!;

    public override string Command => "centcomtemplates";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(Enum.GetNames<CentComTemplateKind>().Select(n => new CompletionOption(n)),
                Loc.GetString("cmd-centcomtemplates-hint-kind"))
            : CompletionResult.Empty;
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        var kind = CentComTemplateKind.Announcement;
        if (args.Length > 1 || args.Length == 1 && !Enum.TryParse(args[0], true, out kind))
        {
            shell.WriteError(Help);
            return;
        }

        _eui.OpenEui(new CentComTemplatesEui(kind), player);
    }
}
