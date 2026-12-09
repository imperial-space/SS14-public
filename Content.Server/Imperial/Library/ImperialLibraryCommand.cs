using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server.Imperial.Library;

/// <summary>library list | delete id | restore id | spawn id — admin_only.dm TG.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class ImperialLibraryCommand : LocalizedCommands
{
    [Dependency] private readonly IEntityManager _entities = default!;

    public override string Command => "library";
    public override string Description => Loc.GetString("cmd-library-desc");
    public override string Help => Loc.GetString("cmd-library-help");

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        var system = _entities.System<ImperialLibrarySystem>();
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(new[] { "list", "delete", "restore", "spawn" }, "<list|delete|restore|spawn>"),
            2 when args[0] != "list" => CompletionResult.FromHintOptions(
                system.Archive.Select(b => new CompletionOption(b.Id.ToString(), b.Title)), "<id>"),
            _ => CompletionResult.Empty,
        };
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var system = _entities.System<ImperialLibrarySystem>();
        if (args.Length == 1 && args[0] == "list")
        {
            foreach (var book in system.Archive)
                shell.WriteLine($"#{book.Id} «{book.Title}» — {book.Author} [{book.Category}], {book.Ckey}, {book.Date}{(book.Deleted ? " (удалена)" : string.Empty)}");
            return;
        }

        if (args.Length != 2 || !int.TryParse(args[1], out var id))
        {
            shell.WriteError(Help);
            return;
        }

        switch (args[0])
        {
            case "delete":
            case "restore":
                shell.WriteLine(Loc.GetString(system.SetDeleted(id, args[0] == "delete") ? "cmd-library-done" : "cmd-library-not-found"));
                break;
            case "spawn":
                if (shell.Player?.AttachedEntity is not { } player || system.Archive.FirstOrDefault(b => b.Id == id) is not { } book)
                {
                    shell.WriteError(Loc.GetString("cmd-library-not-found"));
                    return;
                }
                system.SpawnBook(_entities.GetComponent<TransformComponent>(player).Coordinates, book.Title, book.Author, book.Content);
                break;
            default:
                shell.WriteError(Help);
                break;
        }
    }
}
