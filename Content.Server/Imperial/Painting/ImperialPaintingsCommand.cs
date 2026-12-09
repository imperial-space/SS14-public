using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server.Imperial.Painting;

/// <summary>paintings list | delete md5 | spawn md5 — PaintingAdminPanel TG.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class ImperialPaintingsCommand : LocalizedCommands
{
    [Dependency] private readonly IEntityManager _entities = default!;

    public override string Command => "paintings";
    public override string Description => Loc.GetString("cmd-paintings-desc");
    public override string Help => Loc.GetString("cmd-paintings-help");

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        var system = _entities.System<ImperialPaintingSystem>();
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(new[] { "list", "delete", "spawn" }, "<list|delete|spawn>"),
            2 when args[0] != "list" => CompletionResult.FromHintOptions(
                system.Archive.Select(p => new CompletionOption(p.Md5, p.Title)), "<md5>"),
            _ => CompletionResult.Empty,
        };
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var system = _entities.System<ImperialPaintingSystem>();
        if (args.Length == 1 && args[0] == "list")
        {
            foreach (var painting in system.Archive)
                shell.WriteLine($"{painting.Md5} — «{painting.Title}», {painting.CreatorName} ({painting.CreatorKey}), {painting.Width}x{painting.Height}, [{string.Join(", ", painting.Tags)}]");
            return;
        }

        if (args.Length != 2)
        {
            shell.WriteError(Help);
            return;
        }

        switch (args[0])
        {
            case "delete":
                shell.WriteLine(Loc.GetString(system.DeleteArchived(args[1]) ? "cmd-paintings-deleted" : "cmd-paintings-not-found"));
                break;
            case "spawn":
                if (shell.Player?.AttachedEntity is not { } player
                    || system.Archive.FirstOrDefault(p => p.Md5 == args[1]) is not { } painting
                    || system.SpawnCanvas(painting, _entities.GetComponent<TransformComponent>(player).Coordinates) == null)
                {
                    shell.WriteError(Loc.GetString("cmd-paintings-not-found"));
                    return;
                }
                break;
            default:
                shell.WriteError(Help);
                break;
        }
    }
}
