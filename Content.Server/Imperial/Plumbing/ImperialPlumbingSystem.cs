using System.Linq;
using System.Numerics;
using Content.Server.Power.EntitySystems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Imperial.Plumbing;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.Plumbing;

/// <summary>
/// Сантехника TG (code/modules/plumbing, datums/components/plumbing): трубы на пяти слоях, сети труб (ductnet)
/// и раз в секунду (SSplumbing) каждая принимающая сторона просит у отдающих в своей сети до 10 единиц.
/// Сети пересчитываются каждый тик — так не нужно следить за установкой и разборкой труб.
/// </summary>
public sealed partial class ImperialPlumbingSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solution = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly PowerReceiverSystem _power = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;

    /// <summary>MACHINE_REAGENT_TRANSFER.</summary>
    public static readonly FixedPoint2 Transfer = 10;

    private static readonly TimeSpan TickTime = TimeSpan.FromSeconds(1);
    private static readonly Direction[] Cardinals = { Direction.North, Direction.South, Direction.East, Direction.West };

    private TimeSpan _nextTick;

    /// <summary>Порт машины: сторона (для машины лицом на юг), её направление на сетке, слой и сеть.</summary>
    private sealed class Port
    {
        public EntityUid Owner;
        public Direction Relative;
        public Direction World;
        public int Layer;
        public bool Demand;
        public int Net = -1;
    }

    private readonly List<Port> _ports = new();
    private readonly Dictionary<int, List<Port>> _suppliers = new();

    public override void Initialize()
    {
        base.Initialize();
        InitializeMachines();
        InitializeUi();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextTick)
            return;
        _nextTick = now + TickTime;

        BuildNetworks();
        ProcessRequests();
        UpdateMachines((float) TickTime.TotalSeconds);

        var query = EntityQueryEnumerator<ImperialPlumberComponent>();
        while (query.MoveNext(out var uid, out var plumber))
        {
            if (_ui.IsUiOpen(uid, ImperialPlumbingUiKey.Key))
                UpdateUi((uid, plumber));
        }
    }

    #region Сети

    private static byte DirBit(Direction dir) => dir switch
    {
        Direction.North => 1,
        Direction.South => 2,
        Direction.East => 4,
        Direction.West => 8,
        _ => 0,
    };

    /// <summary>Сторона машины → направление на сетке с учётом поворота (setDir у TG).</summary>
    private static Direction Rotate(Direction relative, Angle rotation)
    {
        var vec = rotation.RotateVec(relative.ToVec());
        if (Math.Abs(vec.X) > Math.Abs(vec.Y))
            return vec.X > 0 ? Direction.East : Direction.West;
        return vec.Y > 0 ? Direction.North : Direction.South;
    }

    /// <summary>Машина работает, только если прикручена и (если нужно) запитана.</summary>
    public bool Active(EntityUid uid, ImperialPlumberComponent plumber, TransformComponent? xform = null)
    {
        xform ??= Transform(uid);
        if (!xform.Anchored)
            return false;
        return !plumber.NeedsPower || _power.IsPowered(uid);
    }

    private void BuildNetworks()
    {
        _ports.Clear();
        _suppliers.Clear();

        // Трубы: (сетка, клетка, слой) → индекс; объединение соседних труб одного слоя.
        var ducts = new List<(EntityUid Uid, ImperialDuctComponent Comp, EntityUid Grid, Vector2i Tile)>();
        var ductAt = new Dictionary<(EntityUid, Vector2i, int), int>();
        var ductQuery = EntityQueryEnumerator<ImperialDuctComponent, TransformComponent>();
        while (ductQuery.MoveNext(out var uid, out var duct, out var xform))
        {
            if (!xform.Anchored || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
                continue;
            var tile = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
            var key = (grid, tile, duct.Layer);
            if (ductAt.ContainsKey(key))
                continue; // две трубы одного слоя на клетке — вторая не работает, как overlap у TG
            ductAt[key] = ducts.Count;
            ducts.Add((uid, duct, grid, tile));
        }

        var parent = Enumerable.Range(0, ducts.Count).ToArray();
        int Find(int i)
        {
            while (parent[i] != i)
                i = parent[i] = parent[parent[i]];
            return i;
        }

        var masks = new byte[ducts.Count];
        for (var i = 0; i < ducts.Count; i++)
        {
            var (_, comp, grid, tile) = ducts[i];
            foreach (var dir in Cardinals)
            {
                if (!ductAt.TryGetValue((grid, tile + dir.ToIntVec(), comp.Layer), out var other))
                    continue;
                masks[i] |= DirBit(dir);
                var a = Find(i);
                var b = Find(other);
                if (a != b)
                    parent[a] = b;
            }
        }

        // Порты машин.
        var nextNet = ducts.Count;
        var portAt = new Dictionary<(EntityUid, Vector2i, Direction, int), Port>();
        var plumberQuery = EntityQueryEnumerator<ImperialPlumberComponent, TransformComponent>();
        while (plumberQuery.MoveNext(out var uid, out var plumber, out var xform))
        {
            if (!Active(uid, plumber, xform) || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
                continue;

            var tile = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
            var rotation = xform.LocalRotation;
            var layers = plumber.AllLayers ? Enumerable.Range(1, ImperialPlumbing.Layers) : new[] { plumber.Layer };
            foreach (var layer in layers)
            {
                AddPorts(plumber.Demand, true);
                AddPorts(plumber.Supply, false);

                void AddPorts(List<Direction> dirs, bool demand)
                {
                    foreach (var rel in dirs)
                    {
                        var port = new Port { Owner = uid, Relative = rel, World = Rotate(rel, rotation), Layer = layer, Demand = demand };
                        _ports.Add(port);
                        portAt[(grid, tile, port.World, layer)] = port;

                        if (ductAt.TryGetValue((grid, tile + port.World.ToIntVec(), layer), out var ductIndex))
                        {
                            port.Net = Find(ductIndex);
                            masks[ductIndex] |= DirBit(port.World.GetOpposite());
                        }
                    }
                }
            }
        }

        // Машины вплотную: отдающий порт смотрит в принимающий соседа — своя маленькая сеть.
        foreach (var ((grid, tile, dir, layer), port) in portAt)
        {
            if (port.Net >= 0 || !port.Demand)
                continue;
            if (!portAt.TryGetValue((grid, tile + dir.ToIntVec(), dir.GetOpposite(), layer), out var other) || other.Demand || other.Net >= 0)
                continue;
            port.Net = other.Net = nextNet++;
        }

        foreach (var port in _ports)
        {
            if (port.Demand || port.Net < 0)
                continue;
            if (!_suppliers.TryGetValue(port.Net, out var list))
                _suppliers[port.Net] = list = new List<Port>();
            list.Add(port);
        }

        // Внешний вид труб.
        for (var i = 0; i < ducts.Count; i++)
        {
            var comp = ducts[i].Comp;
            if (comp.Connections == masks[i])
                continue;
            comp.Connections = masks[i];
            Dirty(ducts[i].Uid, comp);
        }
    }

    #endregion

    #region Передача

    public bool TryGetSolution(EntityUid uid, ImperialPlumberComponent plumber, out Entity<SolutionComponent> soln, out Solution solution)
    {
        if (_solution.TryGetSolution(uid, plumber.Solution, out var found, out var sol))
        {
            soln = found.Value;
            solution = sol;
            return true;
        }

        soln = default;
        solution = default!;
        return false;
    }

    /// <summary>process(): каждая принимающая сторона просит у сети, если ей есть куда принимать.</summary>
    private void ProcessRequests()
    {
        foreach (var port in _ports)
        {
            if (!port.Demand || port.Net < 0 || !_suppliers.TryGetValue(port.Net, out var suppliers) || Deleted(port.Owner)
                || !TryComp<ImperialPlumberComponent>(port.Owner, out var plumber))
                continue;

            if (!GetReceiver(port.Owner, plumber, out var receiver, out var receiverSolution) || receiverSolution.AvailableVolume <= 0)
                continue;

            var requests = GetRequests(port.Owner, plumber, port.Relative, receiverSolution, suppliers);
            if (requests == null)
                continue;

            foreach (var (reagent, amount) in requests)
            {
                if (amount <= 0 || receiverSolution.AvailableVolume <= 0)
                    break;
                ProcessRequest(port, suppliers, receiver, receiverSolution, FixedPoint2.Min(amount, receiverSolution.AvailableVolume), reagent);
            }
        }
    }

    /// <summary>send_request(): обычная сторона берёт до 10 единиц, а с ограничением — поровну каждого из первых N реагентов.</summary>
    private List<(string? Reagent, FixedPoint2 Amount)>? DefaultRequests(ImperialPlumberComponent plumber, Solution receiver, List<Port> suppliers, FixedPoint2 amount)
    {
        if (plumber.DistinctCap == int.MaxValue)
            return new() { (null, amount) };

        var distinct = new List<string>();
        foreach (var reagent in receiver.Contents)
        {
            if (!distinct.Contains(reagent.Reagent.Prototype))
                distinct.Add(reagent.Reagent.Prototype);
        }
        foreach (var supplier in suppliers)
        {
            if (!TryComp<ImperialPlumberComponent>(supplier.Owner, out var comp) || !TryGetSolution(supplier.Owner, comp, out _, out var sol))
                continue;
            foreach (var reagent in sol.Contents)
            {
                if (!distinct.Contains(reagent.Reagent.Prototype))
                    distinct.Add(reagent.Reagent.Prototype);
            }
        }

        if (distinct.Count > plumber.DistinctCap)
            distinct.RemoveRange(plumber.DistinctCap, distinct.Count - plumber.DistinctCap);
        if (distinct.Count == 0)
            return null;

        var each = amount / distinct.Count;
        return distinct.Select(r => ((string?) r, each)).ToList();
    }

    /// <summary>process_request(): поровну с каждого поставщика сети, который может отдать.</summary>
    private void ProcessRequest(Port port, List<Port> suppliers, Entity<SolutionComponent> receiver, Solution receiverSolution, FixedPoint2 amount, string? reagent)
    {
        var valid = new List<Port>();
        foreach (var supplier in suppliers)
        {
            if (supplier.Owner != port.Owner && CanGive(supplier, amount, reagent))
                valid.Add(supplier);
        }

        var left = valid.Count;
        if (left == 0)
            return;

        var target = receiverSolution.Volume + amount;
        foreach (var supplier in valid)
        {
            var share = (target - receiverSolution.Volume) / left;
            left--;
            if (share <= 0)
                continue;

            var taken = Take(supplier, share, reagent);
            if (taken == null || taken.Volume <= 0)
                continue;

            _solution.TryAddSolution(receiver, taken);
        }
    }

    /// <summary>can_give(): есть что отдать (и нужного реагента), машина не против.</summary>
    private bool CanGive(Port supplier, FixedPoint2 amount, string? reagent)
    {
        if (amount <= 0 || !TryComp<ImperialPlumberComponent>(supplier.Owner, out var plumber)
            || !TryGetSolution(supplier.Owner, plumber, out _, out var solution) || solution.Volume <= 0)
            return false;

        if (reagent != null && !solution.Contents.Any(r => r.Reagent.Prototype == reagent))
            return false;

        return MachineCanGive(supplier.Owner, supplier.Relative, reagent, solution);
    }

    /// <summary>transfer_to(): забрать у поставщика; фильтр, разделитель и камера ограничивают, что и сколько отдают.</summary>
    private Solution? Take(Port supplier, FixedPoint2 amount, string? reagent)
    {
        if (!TryComp<ImperialPlumberComponent>(supplier.Owner, out var plumber) || !TryGetSolution(supplier.Owner, plumber, out var soln, out var solution))
            return null;

        amount = MachineLimit(supplier.Owner, supplier.Relative, amount);
        if (amount <= 0)
            return null;

        var excluded = MachineExcluded(supplier.Owner, supplier.Relative, solution);
        Solution taken;
        if (reagent != null)
            taken = solution.SplitSolutionWithOnly(amount, reagent);
        else if (excluded.Count > 0)
            taken = solution.SplitSolutionWithout(amount, excluded.ToArray());
        else
            taken = solution.SplitSolution(amount);

        _solution.UpdateChemicals(soln);
        return taken;
    }

    #endregion
}
