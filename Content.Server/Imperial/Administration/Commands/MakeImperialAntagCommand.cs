using Content.Server.Administration;
using Content.Server.Antag;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.Imperial.Heretic.Rule;
using Content.Server.Imperial.Obsessed;
using Content.Server.Imperial.Spy;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.Administration.Commands;

[AdminCommand(AdminFlags.Fun)]
public sealed class MakeImperialAntagCommand : LocalizedCommands
{
    [Dependency] private readonly IEntityManager _entityManager = default!;
    [Dependency] private readonly IPlayerManager _players = default!;

    private static readonly EntProtoId CultRule = "Cult";
    private static readonly EntProtoId BlobRule = "Blob";
    private static readonly EntProtoId HereticRule = "HereticGameRule";
    public override string Command => "makeimperialantag";
    public override string Description => "Make a player a cultist, blob, heretic, changeling, spy, or obsessed.";
    public override string Help => "makeimperialantag <ckey> <cult|blob|heretic|changeling|spy|obsessed> [obsession ckey]";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
        {
            return CompletionResult.FromHintOptions(
                CompletionHelper.SessionNames(players: _players),
                "<ckey>");
        }

        if (args.Length == 3 && args[1] == "obsessed")
        {
            return CompletionResult.FromHintOptions(
                CompletionHelper.SessionNames(players: _players),
                "[obsession ckey]");
        }

        if (args.Length == 2)
        {
            return CompletionResult.FromHintOptions(
                [
                    new CompletionOption("cult", "Make the player a cultist."),
                    new CompletionOption("blob", "Make the player a blob."),
                    new CompletionOption("heretic", "Make the player a heretic."),
                    new CompletionOption("changeling", "Make the player a changeling."),
                    new CompletionOption("spy", "Make the player a spy."),
                    new CompletionOption("obsessed", "Make the player obsessed (optionally with a chosen obsession).")
                ],
                "<cult|blob|heretic|changeling|spy|obsessed>");
        }

        return CompletionResult.Empty;
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var antag = _entityManager.System<AntagSelectionSystem>();

        if (args.Length is < 2 or > 3)
        {
            shell.WriteError($"Usage: {Help}");
            return;
        }

        if (!_players.TryGetSessionByUsername(args[0], out var player))
        {
            shell.WriteError("Player is not connected.");
            return;
        }

        switch (args[1].ToLowerInvariant())
        {
            case "changeling":
                antag.ForceMakeAntag<Content.Server.Imperial.Changeling.ImperialChangelingRuleComponent>(player, "ImperialChangelingRule");
                shell.WriteLine($"Made {player.Name} a changeling.");
                break;

            case "cult":
                antag.ForceMakeAntag<Content.Server.Imperial.Cult.Components.ImperialCultRuleComponent>(player, CultRule);
                shell.WriteLine($"Made {player.Name} a cultist.");
                break;

            case "blob":
                antag.ForceMakeAntag<BlobRuleComponent>(player, BlobRule);
                shell.WriteLine($"Made {player.Name} a blob.");
                break;

            case "heretic":
                antag.ForceMakeAntag<HereticRuleComponent>(player, HereticRule);
                shell.WriteLine($"Made {player.Name} a heretic.");
                break;

            case "spy":
                if (_entityManager.System<ImperialSpyRuleSystem>().TryMakeSpy(player))
                    shell.WriteLine($"Made {player.Name} a spy.");
                else
                    shell.WriteError($"Could not make {player.Name} a spy: no body or mind, or already a spy.");
                break;

            case "obsessed":
                EntityUid? obsession = null;
                if (args.Length == 3)
                {
                    if (!_players.TryGetSessionByUsername(args[2], out var target) || target.AttachedEntity is not { } body)
                    {
                        shell.WriteError("Obsession player is not connected or has no body.");
                        return;
                    }
                    obsession = body;
                }

                if (_entityManager.System<ImperialObsessedRuleSystem>().TryMakeObsessed(player, obsession))
                    shell.WriteLine($"Made {player.Name} obsessed.");
                else
                    shell.WriteError($"Could not make {player.Name} obsessed: no body, mind or valid obsession, or already obsessed.");
                break;

            default:
                shell.WriteError("Role must be one of: cult, blob, heretic, changeling, spy, obsessed.");
                break;
        }
    }
}
