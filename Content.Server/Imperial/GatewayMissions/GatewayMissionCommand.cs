using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.Imperial.Gateway;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.GatewayMissions;

/// <summary>gatewaymission list | load ID [задержка, мин] — загрузить гейтвей-миссию TG.</summary>
[AdminCommand(AdminFlags.Mapping)]
public sealed class GatewayMissionCommand : LocalizedCommands
{
    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;

    public override string Command => "gatewaymission";
    public override string Description => Loc.GetString("cmd-gatewaymission-desc");
    public override string Help => Loc.GetString("cmd-gatewaymission-help");

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(new[] { "list", "load" }, "<list|load>"),
            2 when args[0] == "load" => CompletionResult.FromHintOptions(
                _proto.EnumeratePrototypes<ImperialGatewayMissionPrototype>().Select(p => new CompletionOption(p.ID, p.Name)), "<миссия>"),
            3 => CompletionResult.FromHint("[задержка, мин]"),
            _ => CompletionResult.Empty,
        };
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var system = _entities.System<ImperialGatewayMissionSystem>();
        if (args.Length == 1 && args[0] == "list")
        {
            foreach (var mission in system.Missions)
                shell.WriteLine($"{mission.ID} — {mission.Name}");
            return;
        }

        if (args.Length is < 2 or > 3 || args[0] != "load" || !_proto.TryIndex<ImperialGatewayMissionPrototype>(args[1], out var proto))
        {
            shell.WriteError(Help);
            return;
        }

        var delay = args.Length == 3 && float.TryParse(args[2], out var minutes) ? TimeSpan.FromMinutes(minutes) : TimeSpan.Zero;
        shell.WriteLine(system.Load(proto, delay) is { } map
            ? $"Миссия {proto.Name} загружена на карту {map}."
            : "Не удалось загрузить миссию.");
    }
}
