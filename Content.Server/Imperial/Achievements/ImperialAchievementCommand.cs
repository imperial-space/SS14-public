using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.Imperial.Achievements;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.Achievements;

/// <summary>achievement give|reset игрок ID [значение] — админ-панель достижений TG (admin_panel.dm).</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed class ImperialAchievementCommand : LocalizedCommands
{
    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;

    public override string Command => "achievement";
    public override string Description => Loc.GetString("cmd-achievement-desc");
    public override string Help => Loc.GetString("cmd-achievement-help");

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(new[] { "give", "reset" }, "<give|reset>"),
            2 => CompletionResult.FromHintOptions(CompletionHelper.SessionNames(players: _players), "<игрок>"),
            3 => CompletionResult.FromHintOptions(
                _proto.EnumeratePrototypes<ImperialAchievementPrototype>().Select(p => new CompletionOption(p.ID, Loc.GetString(p.Name))), "<достижение>"),
            4 => CompletionResult.FromHint("[значение]"),
            _ => CompletionResult.Empty,
        };
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 3 or > 4 || args[0] is not ("give" or "reset"))
        {
            shell.WriteError(Help);
            return;
        }

        if (!_players.TryGetSessionByUsername(args[1], out var session))
        {
            shell.WriteError(Loc.GetString("cmd-achievement-no-player", ("name", args[1])));
            return;
        }

        if (!_proto.HasIndex<ImperialAchievementPrototype>(args[2]))
        {
            shell.WriteError(Loc.GetString("cmd-achievement-no-id", ("id", args[2])));
            return;
        }

        var system = _entities.System<ImperialAchievementsSystem>();
        if (args[0] == "reset")
        {
            system.Reset(session, args[2]);
        }
        else
        {
            var value = args.Length == 4 && int.TryParse(args[3], out var parsed) ? parsed : 1;
            system.Award(session, args[2], value, args.Length == 4 ? args[3] : null);
        }

        shell.WriteLine(Loc.GetString("cmd-achievement-done"));
    }
}
