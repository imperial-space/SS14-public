using System.Numerics;
using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.Maps;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Console;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.Holodeck;

/// <summary>
/// holodeck build [nopower] — комната голодека 9×10 у ног админа: стены, дверь, угол голодека и консоль у входа.
/// На картах SS14 голодека нет, а маппинг этим переносом не трогается.
/// </summary>
[AdminCommand(AdminFlags.Mapping)]
public sealed class HolodeckCommand : LocalizedCommands
{
    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly ITileDefinitionManager _tiles = default!;

    private static readonly EntProtoId WallReinforced = "WallReinforced";
    private static readonly EntProtoId ImperialHolodeckOrigin = "ImperialHolodeckOrigin";
    private static readonly EntProtoId ImperialHolodeckConsole = "ImperialHolodeckConsole";

    public override string Command => "holodeck";
    public override string Description => Loc.GetString("cmd-holodeck-desc");
    public override string Help => Loc.GetString("cmd-holodeck-help");

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(new[] { "build" }, "<build>"),
            2 => CompletionResult.FromHintOptions(new[] { "nopower" }, "[nopower]"),
            _ => CompletionResult.Empty,
        };
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 1 || args[0] != "build" || shell.Player?.AttachedEntity is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }
        var xform = _entities.GetComponent<TransformComponent>(player);
        if (xform.GridUid is not { } gridUid || !_entities.TryGetComponent<MapGridComponent>(gridUid, out var grid))
        {
            shell.WriteError("Нужно стоять на сетке.");
            return;
        }

        var map = _entities.System<SharedMapSystem>();
        var start = map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var floor = new Tile(_tiles["FloorDark"].TileId);
        var tiles = new List<(Vector2i, Tile)>();
        // Комната 9×10 и стены вокруг; дверь снизу посередине, консоль перед ней.
        for (var x = -1; x <= 9; x++)
        for (var y = -2; y <= 10; y++)
            tiles.Add((start + new Vector2i(x, y), floor));
        map.SetTiles(gridUid, grid, tiles);

        EntityUid SpawnAt(string proto, int x, int y) =>
            _entities.SpawnEntity(proto, new EntityCoordinates(gridUid, start + new Vector2(x + 0.5f, y + 0.5f)));

        for (var x = -1; x <= 9; x++)
        {
            SpawnAt(x == 4 ? "AirlockGlass" : "WallReinforced", x, -1);
            SpawnAt(WallReinforced, x, 10);
        }
        for (var y = 0; y < 10; y++)
        {
            SpawnAt(WallReinforced, -1, y);
            SpawnAt(WallReinforced, 9, y);
        }
        SpawnAt(ImperialHolodeckOrigin, 0, 0);
        var console = SpawnAt(ImperialHolodeckConsole, 6, -2);
        if (args.Length > 1 && args[1] == "nopower")
            _entities.System<SharedPowerReceiverSystem>().SetNeedsPower(console, false);
        shell.WriteLine(Loc.GetString("cmd-holodeck-built"));
    }
}
