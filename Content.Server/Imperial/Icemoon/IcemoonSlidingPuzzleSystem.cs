using System.Linq;
using Content.Server.Imperial.Lavaland.Megafauna;
using Content.Shared.Imperial.Lavaland;
using Content.Shared.Interaction;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Imperial.Icemoon;

/// <summary>
/// sliding_puzzle/lavaland: пятнашки 3×3 из каменных столбов с кусочками картинки. Столб, стоящий рядом с пустой клеткой,
/// по нажатию сдвигается в неё; собранная картинка открывает ящик некрополя (25% — является Пузырь).
/// </summary>
[RegisterComponent]
public sealed partial class IcemoonSlidingPuzzleComponent : Component
{
    [DataField] public EntProtoId Pillar = "ImperialPuzzlePillar";
    [DataField] public EntProtoId Piece = "ImperialPuzzlePiece";
    [DataField] public EntProtoId Reward = "ImperialPuzzleRewardCrate";
    [DataField] public EntProtoId Boss = "MobLavalandBubblegum";
    [DataField] public float BossChance = 0.25f;

    public List<EntityUid> Elements = new();
    public int EmptyId;
    public bool Finished;
    public bool Setup;

    [DataField]
    public float ValidateRange = 7f;

    [DataField]
    public float ValidateStrength = 3f;
}

[RegisterComponent]
public sealed partial class IcemoonPuzzlePillarComponent : Component
{
    public int Id;
    public EntityUid Source;
}

public sealed class IcemoonSlidingPuzzleSystem : EntitySystem
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly MapSystem _map = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly MegafaunaAiSystem _ai = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IcemoonPuzzlePillarComponent, ActivateInWorldEvent>(OnPillarActivate);
    }

    /// <summary>get_turf_for_id: 1 — северо-запад, 5 — центр, 9 — юго-восток.</summary>
    private static Vector2i Offset(int id)
    {
        var col = (id - 1) % 3 - 1;
        var row = 1 - (id - 1) / 3;
        return new Vector2i(col, row);
    }

    private bool TryGetBoard(EntityUid source, out Entity<MapGridComponent> grid, out Vector2i center)
    {
        grid = default;
        center = default;
        var xform = Transform(source);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return false;
        grid = (gridUid, gridComp);
        center = _map.TileIndicesFor(gridUid, gridComp, xform.Coordinates);
        return true;
    }

    private EntityCoordinates CellCoords(Entity<MapGridComponent> grid, Vector2i center, int id)
    {
        return _map.GridTileToLocal(grid, grid.Comp, center + Offset(id));
    }

    /// <summary>setup(): одна случайная клетка пуста, остальные кусочки перемешаны; пятнашки всегда решаемы.</summary>
    private void Setup(Entity<IcemoonSlidingPuzzleComponent> ent)
    {
        ent.Comp.Setup = true;
        if (!TryGetBoard(ent, out var grid, out var center))
            return;

        var ids = Enumerable.Range(1, 9).ToList();
        ent.Comp.EmptyId = _random.PickAndTake(ids);
        var piece = Spawn(ent.Comp.Piece, CellCoords(grid, center, ent.Comp.EmptyId));
        _appearance.SetData(piece, MegafaunaVisuals.State, $"piece{ent.Comp.EmptyId}");

        var pieces = new List<int>(ids);
        _random.Shuffle(pieces);

        // is_solvable: число инверсий должно быть чётным, иначе меняем две соседние плитки.
        var inversions = 0;
        for (var i = 0; i < pieces.Count; i++)
        for (var j = i + 1; j < pieces.Count; j++)
        {
            if (pieces[j] < pieces[i])
                inversions++;
        }
        if (inversions % 2 != 0)
            (pieces[0], pieces[1]) = (pieces[1], pieces[0]);

        for (var i = 0; i < ids.Count; i++)
        {
            var pillar = Spawn(ent.Comp.Pillar, CellCoords(grid, center, ids[i]));
            var comp = EnsureComp<IcemoonPuzzlePillarComponent>(pillar);
            comp.Id = pieces[i];
            comp.Source = ent;
            _appearance.SetData(pillar, MegafaunaVisuals.Overlay, $"piece{pieces[i]}");
            ent.Comp.Elements.Add(pillar);
        }
    }

    /// <summary>Столб рядом с пустой клеткой доски сдвигается в неё.</summary>
    private void OnPillarActivate(Entity<IcemoonPuzzlePillarComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !TryComp<IcemoonSlidingPuzzleComponent>(ent.Comp.Source, out var puzzle) || puzzle.Finished)
            return;
        args.Handled = true;

        if (!TryGetBoard(ent.Comp.Source, out var grid, out var center))
            return;

        var occupied = new Dictionary<Vector2i, EntityUid>();
        foreach (var element in puzzle.Elements)
        {
            if (!TerminatingOrDeleted(element))
                occupied[_map.TileIndicesFor(grid, grid.Comp, Transform(element).Coordinates)] = element;
        }

        var here = _map.TileIndicesFor(grid, grid.Comp, Transform(ent).Coordinates);
        foreach (var dir in new[] { new Vector2i(0, 1), new Vector2i(0, -1), new Vector2i(1, 0), new Vector2i(-1, 0) })
        {
            var target = here + dir;
            if (Math.Abs(target.X - center.X) > 1 || Math.Abs(target.Y - center.Y) > 1 || occupied.ContainsKey(target))
                continue;

            _transform.SetCoordinates(ent, _map.GridTileToLocal(grid, grid.Comp, target));
            Validate((ent.Comp.Source, puzzle), grid, center);
            return;
        }
    }

    /// <summary>validate(): каждая плитка на своём месте — головоломка решена.</summary>
    private void Validate(Entity<IcemoonSlidingPuzzleComponent> ent, Entity<MapGridComponent> grid, Vector2i center)
    {
        foreach (var element in ent.Comp.Elements)
        {
            if (TerminatingOrDeleted(element) || !TryComp<IcemoonPuzzlePillarComponent>(element, out var pillar))
                return;
            var at = _map.TileIndicesFor(grid, grid.Comp, Transform(element).Coordinates);
            if (at != center + Offset(pillar.Id))
                return;
        }

        // finish(): столбы рассыпаются, картинка остаётся на полу.
        ent.Comp.Finished = true;
        _ai.ShakeCamera(Transform(ent).Coordinates, ent.Comp.ValidateRange, ent.Comp.ValidateStrength);
        foreach (var element in ent.Comp.Elements)
        {
            var piece = Spawn(ent.Comp.Piece, Transform(element).Coordinates);
            _appearance.SetData(piece, MegafaunaVisuals.State, $"piece{Comp<IcemoonPuzzlePillarComponent>(element).Id}");
            QueueDel(element);
        }

        var bossAlive = EntityQueryEnumerator<Content.Server.Imperial.Lavaland.Bubblegum.BubblegumComponent>().MoveNext(out _, out _);
        var reward = _random.Prob(ent.Comp.BossChance) && !bossAlive ? ent.Comp.Boss : ent.Comp.Reward;
        Spawn(reward, Transform(ent).Coordinates);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<IcemoonSlidingPuzzleComponent>();
        while (query.MoveNext(out var uid, out var puzzle))
        {
            if (!puzzle.Setup)
                Setup((uid, puzzle));
        }
    }
}
