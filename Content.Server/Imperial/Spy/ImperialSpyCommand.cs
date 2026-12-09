using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server.Imperial.Spy;

/// <summary>force_refresh(): обновить заказы всех шпионов. Выдача шпиона — makeimperialantag.</summary>
[AdminCommand(AdminFlags.Fun)]
public sealed class ImperialSpyRefreshCommand : LocalizedCommands
{
    [Dependency] private readonly IEntityManager _entities = default!;

    public override string Command => "imperialspyrefresh";
    public override string Description => Loc.GetString("cmd-imperialspyrefresh-desc");
    public override string Help => Loc.GetString("cmd-imperialspyrefresh-help");

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        _entities.System<ImperialSpyBountySystem>().ForceRefresh();
        shell.WriteLine("Заказы шпионов обновлены.");
    }
}
