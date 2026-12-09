using System.Linq;
using Content.Server.Botany.Components;
using Content.Server.Labels;
using Content.Server.Popups;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Imperial.Plumbing;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Kitchen.Components;
using Content.Shared.Labels.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.Tools.Systems;
using Robust.Shared.Map.Components;

namespace Content.Server.Imperial.Plumbing;

public sealed partial class ImperialPlumbingSystem
{
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly LabelSystem _label = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly SharedToolSystem _tool = default!;
    [Dependency] private readonly Content.Shared.Hands.EntitySystems.SharedHandsSystem _hands = default!;

    private static readonly Robust.Shared.Prototypes.ProtoId<Content.Shared.Tools.ToolQualityPrototype> PulsingQuality = "Pulsing";

    private const float AcclimatorCoefficient = 0.3f;
    private const float ChamberCoefficient = 0.05f;
    private const float TemperatureDiff = 0.5f;

    private const float CountFloorProductsRange = 0.4f;

    private void InitializeMachines()
    {
        EntityManager.EntityInitialized += OnEntityInitialized;
        SubscribeLocalEvent<ImperialPlumberComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<ImperialPlumbingReceiverComponent, InteractUsingEvent>(OnReceiverInteract);
        SubscribeLocalEvent<ImperialPlumbingSenderComponent, InteractUsingEvent>(OnSenderInteract);
        SubscribeLocalEvent<ImperialPlumbingGrinderComponent, InteractUsingEvent>((uid, _, args) => OnFeed(uid, ref args));
        SubscribeLocalEvent<ImperialPlumbingFermenterComponent, InteractUsingEvent>((uid, _, args) => OnFeed(uid, ref args));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        EntityManager.EntityInitialized -= OnEntityInitialized;
    }

    /// <summary>/datum/component/plumbing/hydroponics: гидропонные лотки принимают с юга прямо в почву.</summary>
    private void OnEntityInitialized(Entity<MetaDataComponent> ent)
    {
        if (!HasComp<PlantHolderComponent>(ent) || HasComp<ImperialPlumberComponent>(ent) || !TryComp<PlantHolderComponent>(ent, out var holder))
            return;

        var plumber = AddComp<ImperialPlumberComponent>(ent);
        plumber.Demand = new List<Direction> { Direction.South };
        plumber.Solution = holder.SoilSolutionName;
        plumber.NeedsPower = false;
        Dirty(ent, plumber);
    }

    private void OnExamined(Entity<ImperialPlumberComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || HasComp<PlantHolderComponent>(ent))
            return;

        if (TryGetSolution(ent, ent.Comp, out _, out var solution))
        {
            args.PushMarkup(Loc.GetString("imperial-plumbing-examine-volume", ("max", solution.MaxVolume.Int())));
            if (solution.Volume <= 0)
                args.PushMarkup(Loc.GetString("imperial-plumbing-examine-empty"));
            foreach (var reagent in solution.Contents)
            {
                var name = _proto.TryIndex<ReagentPrototype>(reagent.Reagent.Prototype, out var proto) ? proto.LocalizedName : reagent.Reagent.Prototype;
                args.PushMarkup(Loc.GetString("imperial-plumbing-examine-reagent", ("amount", reagent.Quantity), ("name", name)));
            }
        }

        args.PushMarkup(Loc.GetString(Transform(ent).Anchored ? "imperial-plumbing-examine-anchored" : "imperial-plumbing-examine-unanchored"));
        args.PushMarkup(Loc.GetString("imperial-plumbing-examine-layer", ("layer", ent.Comp.AllLayers ? "1–5" : ent.Comp.Layer.ToString())));
    }

    #region Хуки сети

    /// <summary>recipient_reagents_holder(): маяк сразу отправляет в связанный приёмник.</summary>
    private bool GetReceiver(EntityUid uid, ImperialPlumberComponent plumber, out Entity<SolutionComponent> soln, out Solution solution)
    {
        if (TryComp<ImperialPlumbingSenderComponent>(uid, out var sender))
        {
            soln = default;
            solution = default!;
            return sender.Target is { } target && !Deleted(target) && TryComp<ImperialPlumberComponent>(target, out var targetPlumber)
                && TryGetSolution(target, targetPlumber, out soln, out solution);
        }

        return TryGetSolution(uid, plumber, out soln, out solution);
    }

    /// <summary>send_request() разных машин: null — сейчас ничего не просить.</summary>
    private List<(string? Reagent, FixedPoint2 Amount)>? GetRequests(EntityUid uid, ImperialPlumberComponent plumber, Direction relative, Solution receiver, List<Port> suppliers)
    {
        if (TryComp<ImperialPlumbingAcclimatorComponent>(uid, out var acclimator))
        {
            if (acclimator.State != ImperialAcclimatorState.Filling)
                return null;
            var room = FixedPoint2.New(acclimator.MaxVolume) - receiver.Volume;
            return room > 0 ? DefaultRequests(plumber, receiver, suppliers, FixedPoint2.Min(Transfer, room)) : null;
        }

        if (TryComp<ImperialPlumbingReactionChamberComponent>(uid, out var chamber))
            return ChamberRequests(chamber, receiver);

        if (TryComp<ImperialPlumbingBufferComponent>(uid, out var buffer))
            return buffer.Mode == ImperialBufferMode.Unready ? DefaultRequests(plumber, receiver, suppliers, Transfer) : null;

        if (TryComp<ImperialPlumbingDisposerComponent>(uid, out var disposer))
            return disposer.On ? new() { (null, FixedPoint2.New(disposer.Rate)) } : null;

        if (TryComp<ImperialPlumbingPillPressComponent>(uid, out var press))
        {
            if (receiver.Volume >= FixedPoint2.New(press.Volume) || CountFloorProducts(uid) >= press.MaxFloorProducts)
                return null;
        }

        return DefaultRequests(plumber, receiver, suppliers, Transfer);
    }

    private bool MachineCanGive(EntityUid uid, Direction relative, string? reagent, Solution solution)
    {
        if (TryComp<ImperialPlumbingAcclimatorComponent>(uid, out var acclimator))
            return acclimator.State == ImperialAcclimatorState.Emptying;

        if (TryComp<ImperialPlumbingBufferComponent>(uid, out var buffer))
            return buffer.Mode == ImperialBufferMode.Ready;

        if (TryComp<ImperialPlumbingReactionChamberComponent>(uid, out var chamber))
        {
            if (!chamber.Emptying)
                return false;
            // Отдаём только то, что сверх катализаторов.
            foreach (var r in solution.Contents)
            {
                if (reagent != null && r.Reagent.Prototype != reagent)
                    continue;
                if (r.Quantity > FixedPoint2.New(chamber.Catalysts.GetValueOrDefault(r.Reagent.Prototype)))
                    return true;
            }
            return false;
        }

        if (TryComp<ImperialPlumbingFilterComponent>(uid, out var filter) && reagent != null)
            return FilterAllows(filter, relative, reagent);

        return true;
    }

    private FixedPoint2 MachineLimit(EntityUid uid, Direction relative, FixedPoint2 amount)
    {
        if (TryComp<ImperialPlumbingSplitterComponent>(uid, out var splitter))
        {
            var limit = relative switch
            {
                Direction.South => splitter.Straight,
                Direction.East => splitter.Left,
                Direction.West => splitter.Right,
                _ => 0,
            };
            return FixedPoint2.Min(amount, limit);
        }

        return amount;
    }

    private List<string> MachineExcluded(EntityUid uid, Direction relative, Solution solution)
    {
        var excluded = new List<string>();
        if (TryComp<ImperialPlumbingFilterComponent>(uid, out var filter))
        {
            foreach (var r in solution.Contents)
            {
                if (!FilterAllows(filter, relative, r.Reagent.Prototype))
                    excluded.Add(r.Reagent.Prototype);
            }
        }
        else if (TryComp<ImperialPlumbingReactionChamberComponent>(uid, out var chamber))
        {
            excluded.AddRange(chamber.Catalysts.Keys);
        }
        return excluded;
    }

    /// <summary>can_give_in_direction(): прямо — всё, что не отобрано влево/вправо; влево и вправо — только своё.</summary>
    private static bool FilterAllows(ImperialPlumbingFilterComponent filter, Direction relative, string reagent)
    {
        return relative switch
        {
            Direction.South => !filter.Left.Contains(reagent) && !filter.Right.Contains(reagent),
            Direction.East => filter.Left.Contains(reagent),
            Direction.West => filter.Right.Contains(reagent),
            _ => false,
        };
    }

    #endregion

    #region Работа машин

    private void UpdateMachines(float dt)
    {
        var query = EntityQueryEnumerator<ImperialPlumberComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var plumber, out var xform))
        {
            var active = Active(uid, plumber, xform);
            if (!TryGetSolution(uid, plumber, out var soln, out var solution))
                continue;

            if (TryComp<ImperialPlumbingAcclimatorComponent>(uid, out var acclimator))
                UpdateAcclimator((uid, acclimator), soln, solution, active, dt);
            else if (TryComp<ImperialPlumbingReactionChamberComponent>(uid, out var chamber))
                UpdateChamber((uid, chamber), soln, solution, active, dt);
            else if (TryComp<ImperialPlumbingDisposerComponent>(uid, out var disposer))
                UpdateDisposer((uid, disposer), soln, solution, active, dt);
            else if (TryComp<ImperialPlumbingSynthesizerComponent>(uid, out var synth))
                UpdateSynthesizer((uid, synth), soln, solution, active);
            else if (TryComp<ImperialPlumbingPillPressComponent>(uid, out var press))
                UpdatePillPress((uid, press), soln, solution, active);
            else if (TryComp<ImperialPlumbingBottlerComponent>(uid, out var bottler))
                UpdateBottler((uid, bottler), soln, solution, active, xform);
            else if (TryComp<ImperialPlumbingGrinderComponent>(uid, out var grinder))
                UpdateGrinder((uid, grinder), soln, solution, active);
            else if (TryComp<ImperialPlumbingFermenterComponent>(uid, out var fermenter))
                UpdateFermenter((uid, fermenter), soln, solution, active);
            else if (TryComp<ImperialPlumbingBufferComponent>(uid, out var buffer))
                UpdateBuffer((uid, buffer), solution, active, xform);
            else if (TryComp<ImperialPlumbingSenderComponent>(uid, out var sender))
                SetState(uid, sender.Target != null && active ? "beacon" : "beacon_idle");
        }
    }

    private void SetState(EntityUid uid, string state)
    {
        _appearance.SetData(uid, ImperialPlumbingVisuals.State, state);
    }

    /// <summary>acclimator/process(): греет или охлаждает набранное, на нужной температуре — отдаёт; опустел — снова набирает.</summary>
    private void UpdateAcclimator(Entity<ImperialPlumbingAcclimatorComponent> ent, Entity<SolutionComponent> soln, Solution solution, bool active, float dt)
    {
        var comp = ent.Comp;
        if (comp.State == ImperialAcclimatorState.Emptying && solution.Volume <= 0)
        {
            comp.State = ImperialAcclimatorState.Filling;
            solution.CanReact = false;
        }

        if (comp.State == ImperialAcclimatorState.Filling && solution.Volume >= FixedPoint2.New(comp.MaxVolume) - FixedPoint2.Epsilon)
        {
            solution.CanReact = true;
            comp.State = solution.Temperature > comp.TargetTemperature ? ImperialAcclimatorState.Cooling : ImperialAcclimatorState.Heating;
        }

        if (active && comp.State is ImperialAcclimatorState.Heating or ImperialAcclimatorState.Cooling && solution.Volume > 0)
        {
            comp.State = solution.Temperature > comp.TargetTemperature ? ImperialAcclimatorState.Cooling : ImperialAcclimatorState.Heating;
            var energy = (comp.TargetTemperature - solution.Temperature) * AcclimatorCoefficient * dt * solution.GetHeatCapacity(_proto);
            _solution.AddThermalEnergy(soln, energy);

            if (Math.Abs(solution.Temperature - comp.TargetTemperature) <= TemperatureDiff)
            {
                _solution.SetTemperature(soln, comp.TargetTemperature);
                comp.State = ImperialAcclimatorState.Emptying;
            }
        }

        SetState(ent, !active ? "acclimator" : comp.State switch
        {
            ImperialAcclimatorState.Filling => "acclimator_fill",
            ImperialAcclimatorState.Heating => "acclimator_hot",
            ImperialAcclimatorState.Cooling => "acclimator_cold",
            _ => "acclimator_empty",
        });
    }

    /// <summary>reaction_chamber send_request(): по очереди набирает нужное, катализаторы — когда угодно.</summary>
    private List<(string? Reagent, FixedPoint2 Amount)>? ChamberRequests(ImperialPlumbingReactionChamberComponent chamber, Solution solution)
    {
        if (chamber.Emptying || chamber.Required.Count + chamber.Catalysts.Count == 0)
            return null;

        var requests = new List<(string? Reagent, FixedPoint2 Amount)>();
        foreach (var (reagent, wanted) in chamber.Catalysts.Concat(chamber.Required))
        {
            var present = solution.Contents.Where(r => r.Reagent.Prototype == reagent).Sum(r => r.Quantity.Float());
            var diff = Math.Min(wanted - present, Transfer.Float());
            if (diff < 0.01f)
                continue;
            requests.Add((reagent, FixedPoint2.New(diff)));
            if (!chamber.Catalysts.ContainsKey(reagent))
                return requests; // обычные реагенты — строго по одному
        }

        return requests.Count > 0 ? requests : null;
    }

    private void UpdateChamber(Entity<ImperialPlumbingReactionChamberComponent> ent, Entity<SolutionComponent> soln, Solution solution, bool active, float dt)
    {
        var comp = ent.Comp;
        SetState(ent, active ? "reaction_chamber_on" : "reaction_chamber");

        if (!comp.Emptying)
        {
            // Всё набрано — смешиваем.
            var ready = comp.Required.Count + comp.Catalysts.Count > 0 && comp.Required.Concat(comp.Catalysts)
                .All(kv => solution.Contents.Where(r => r.Reagent.Prototype == kv.Key).Sum(r => r.Quantity.Float()) >= kv.Value - 0.01f);
            if (ready)
            {
                solution.CanReact = true;
                comp.Emptying = true;
                _solution.UpdateChemicals(soln);
            }
        }

        if (comp.Emptying && ExcludingCatalysts(comp, solution) <= 0.01f)
        {
            comp.Emptying = false;
            solution.CanReact = false;
        }

        if (!active || solution.Volume <= 0 || comp.Emptying && !solution.CanReact)
            return;

        // Подогрев до целевой температуры, пока набирает или идёт реакция.
        var energy = (comp.TargetTemperature - solution.Temperature) * ChamberCoefficient * dt * solution.GetHeatCapacity(_proto);
        _solution.AddThermalEnergy(soln, energy);
    }

    private static float ExcludingCatalysts(ImperialPlumbingReactionChamberComponent chamber, Solution solution)
    {
        var total = 0f;
        foreach (var r in solution.Contents)
            total += Math.Max(0f, r.Quantity.Float() - chamber.Catalysts.GetValueOrDefault(r.Reagent.Prototype));
        return total;
    }

    private void UpdateDisposer(Entity<ImperialPlumbingDisposerComponent> ent, Entity<SolutionComponent> soln, Solution solution, bool active, float dt)
    {
        var working = active && ent.Comp.On && solution.Volume > 0;
        SetState(ent, working ? "disposal_working" : "disposal");
        if (!working)
            return;

        solution.RemoveSolution(FixedPoint2.New(ent.Comp.Rate * dt));
        _solution.UpdateChemicals(soln);
    }

    /// <summary>synthesizer/process(): держит в себе не меньше выбранного количества реагента.</summary>
    private void UpdateSynthesizer(Entity<ImperialPlumbingSynthesizerComponent> ent, Entity<SolutionComponent> soln, Solution solution, bool active)
    {
        var comp = ent.Comp;
        var color = comp.Reagent != null && _proto.TryIndex<ReagentPrototype>(comp.Reagent, out var proto) ? proto.SubstanceColor : Color.White;
        _appearance.SetData(ent, ImperialPlumbingVisuals.OverlayColor, color);

        if (!active || comp.Reagent == null || comp.Amount <= 0 || solution.Volume >= comp.Amount)
            return;

        _solution.TryAddReagent(soln, comp.Reagent, comp.Amount);
    }

    private int CountFloorProducts(EntityUid uid)
    {
        var count = 0;
        foreach (var ent in _lookup.GetEntitiesInRange(Transform(uid).Coordinates, CountFloorProductsRange, LookupFlags.Uncontained))
        {
            if (ent != uid && HasComp<ItemComponent>(ent) && HasComp<SolutionContainerManagerComponent>(ent))
                count++;
        }
        return count;
    }

    /// <summary>pill_press/process(): набралась доза — выдаёт таблетку или бутылочку под себя.</summary>
    private void UpdatePillPress(Entity<ImperialPlumbingPillPressComponent> ent, Entity<SolutionComponent> soln, Solution solution, bool active)
    {
        var comp = ent.Comp;
        var dose = FixedPoint2.New(comp.Volume);
        if (!active || solution.Volume < dose)
            return;

        var pill = comp.Product == "pill";
        var product = Spawn(pill ? comp.PillPrototype : comp.BottlePrototype, Transform(ent).Coordinates);
        var solutionName = pill ? SharedChemMaster.PillSolutionName : SharedChemMaster.BottleSolutionName;
        _solution.EnsureSolutionEntity(product, solutionName, out var productSolution, dose);
        if (productSolution is not { } target)
        {
            QueueDel(product);
            return;
        }

        var taken = solution.SplitSolution(dose);
        _solution.UpdateChemicals(soln);
        _solution.TryAddSolution(target, taken);

        if (pill && TryComp<Content.Shared.Chemistry.Components.PillComponent>(product, out var pillComp))
        {
            pillComp.PillType = comp.PillType;
            Dirty(product, pillComp);
        }

        _label.Label(product, Loc.GetString(pill ? "imperial-plumbing-pill-name" : "imperial-plumbing-bottle-name", ("name", comp.ProductName)));
    }

    /// <summary>
    /// bottler/process(): тара позади (inputspot) наполняется и уходит вперёд (goodspot);
    /// если не влезает — уходит вбок (badspot).
    /// </summary>
    private void UpdateBottler(Entity<ImperialPlumbingBottlerComponent> ent, Entity<SolutionComponent> soln, Solution solution, bool active, TransformComponent xform)
    {
        var amount = FixedPoint2.New(ent.Comp.Amount);
        if (!active || solution.Volume < amount || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        var tile = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
        var forward = Rotate(Direction.South, xform.LocalRotation);
        var good = tile + forward.ToIntVec();
        var input = tile + forward.GetOpposite().ToIntVec();
        var bad = tile + Rotate(Direction.West, xform.LocalRotation).ToIntVec();

        foreach (var item in _lookup.GetLocalEntitiesIntersecting(grid, input, flags: LookupFlags.Uncontained))
        {
            if (!HasComp<ItemComponent>(item) || !TryComp<RefillableSolutionComponent>(item, out var refillable)
                || !_solution.TryGetSolution(item, refillable.Solution, out var target, out var targetSolution))
                continue;

            if (targetSolution.AvailableVolume >= amount)
            {
                var taken = solution.SplitSolution(amount);
                _solution.UpdateChemicals(soln);
                _solution.TryAddSolution(target.Value, taken);
                _transform.SetCoordinates(item, _map.GridTileToLocal(grid, gridComp, good));
            }
            else
            {
                _transform.SetCoordinates(item, _map.GridTileToLocal(grid, gridComp, bad));
            }
            return;
        }
    }

    /// <summary>grinder_chemical: всё, что бросили на него, перемалывается (или выжимается) в его бак.</summary>
    private void UpdateGrinder(Entity<ImperialPlumbingGrinderComponent> ent, Entity<SolutionComponent> soln, Solution solution, bool active)
    {
        if (!active)
            return;

        foreach (var item in _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.UpdateGrinderRange, LookupFlags.Uncontained))
        {
            if (item == ent.Owner || !HasComp<ItemComponent>(item) || !TryComp<ExtractableComponent>(item, out var extractable))
                continue;

            Solution? result = null;
            if (ent.Comp.Juice && extractable.JuiceSolution is { } juice)
            {
                result = juice.Clone();
                if (TryComp<StackComponent>(item, out var stack))
                    result.ScaleSolution(stack.Count);
            }
            else if (!ent.Comp.Juice && extractable.GrindableSolutionName is { } name && _solution.TryGetSolution(item, name, out _, out var ground))
            {
                result = ground.Clone();
            }

            if (result == null || solution.AvailableVolume < result.Volume)
                continue;

            _solution.TryAddSolution(soln, result);
            QueueDel(item);
            return;
        }
    }

    /// <summary>fermenter/ferment(): урожай превращается в выпивку, количество — от потенции.</summary>
    private void UpdateFermenter(Entity<ImperialPlumbingFermenterComponent> ent, Entity<SolutionComponent> soln, Solution solution, bool active)
    {
        if (!active || solution.AvailableVolume <= 0)
            return;

        foreach (var item in _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.UpdateFermenterRange, LookupFlags.Uncontained))
        {
            if (!TryComp<ProduceComponent>(item, out var produce) || produce.SeedId is not { } seedId
                || !ent.Comp.Distill.TryGetValue(seedId, out var reagent))
                continue;

            var potency = produce.Seed?.Potency ?? 10f;
            _solution.TryAddReagent(soln, reagent, FixedPoint2.New(Math.Max(1f, potency * ent.Comp.PotencyFactor)));
            QueueDel(item);
            return;
        }
    }

    /// <summary>
    /// buffer/on_reagent_change(): набрал порог — ждёт; когда ждут все соседние буферы, все отдают; опустел — снова копит.
    /// Соседи — буферы, стоящие вплотную цепочкой (у TG их связывали отвёрткой).
    /// </summary>
    private void UpdateBuffer(Entity<ImperialPlumbingBufferComponent> ent, Solution solution, bool active, TransformComponent xform)
    {
        var comp = ent.Comp;
        if (comp.Mode == ImperialBufferMode.Ready && solution.Volume <= 0)
            comp.Mode = ImperialBufferMode.Unready;
        if (comp.Mode == ImperialBufferMode.Unready && solution.Volume >= FixedPoint2.New(comp.ActivationVolume))
            comp.Mode = ImperialBufferMode.Idle;

        if (comp.Mode == ImperialBufferMode.Idle)
        {
            var group = BufferGroup(ent, xform);
            if (group.All(b => b.Comp.Mode != ImperialBufferMode.Unready))
            {
                foreach (var node in group)
                    node.Comp.Mode = ImperialBufferMode.Ready;
            }
        }

        SetState(ent, !active ? "buffer" : comp.Mode switch
        {
            ImperialBufferMode.Unready => "buffer_red",
            ImperialBufferMode.Idle => "buffer_yellow",
            _ => "buffer_green",
        });
    }

    private List<Entity<ImperialPlumbingBufferComponent>> BufferGroup(Entity<ImperialPlumbingBufferComponent> start, TransformComponent xform)
    {
        var result = new List<Entity<ImperialPlumbingBufferComponent>> { start };
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return result;

        var visited = new HashSet<EntityUid> { start.Owner };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(_map.TileIndicesFor(grid, gridComp, xform.Coordinates));
        while (queue.Count > 0)
        {
            var tile = queue.Dequeue();
            foreach (var dir in Cardinals)
            {
                var next = tile + dir.ToIntVec();
                var anchored = _map.GetAnchoredEntitiesEnumerator(grid, gridComp, next);
                while (anchored.MoveNext(out var other))
                {
                    if (!visited.Add(other.Value) || !TryComp<ImperialPlumbingBufferComponent>(other, out var buffer))
                        continue;
                    result.Add((other.Value, buffer));
                    queue.Enqueue(next);
                }
            }
        }
        return result;
    }

    #endregion

    /// <summary>Положить предмет в измельчитель или ферментер рукой (у TG — бросить на него или ударить им).</summary>
    private void OnFeed(EntityUid machine, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<ItemComponent>(args.Used) || HasComp<Content.Shared.Tools.Components.ToolComponent>(args.Used)
            || HasComp<Content.Shared.RCD.Components.RCDComponent>(args.Used))
            return;

        if (!Transform(machine).Anchored)
        {
            _popup.PopupEntity(Loc.GetString("imperial-plumbing-anchor-first"), machine, args.User);
            return;
        }

        if (!_hands.TryDrop(args.User, args.Used, Transform(machine).Coordinates))
            return;
        args.Handled = true;
    }

    #region Блюспейс

    /// <summary>Мультитулом по приёмнику — запомнить его.</summary>
    private void OnReceiverInteract(Entity<ImperialPlumbingReceiverComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, PulsingQuality))
            return;

        EnsureComp<ImperialPlumbingLinkerComponent>(args.Used).Receiver = ent;
        _popup.PopupEntity(Loc.GetString("imperial-plumbing-receiver-saved"), ent, args.User);
        args.Handled = true;
    }

    /// <summary>multitool_act(): мультитулом с запомненным приёмником по маяку — связать.</summary>
    private void OnSenderInteract(Entity<ImperialPlumbingSenderComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, PulsingQuality))
            return;

        args.Handled = true;
        if (!TryComp<ImperialPlumbingLinkerComponent>(args.Used, out var linker) || linker.Receiver is not { } receiver || Deleted(receiver))
        {
            _popup.PopupEntity(Loc.GetString("imperial-plumbing-invalid-buffer"), ent, args.User);
            return;
        }

        ent.Comp.Target = receiver;
        _popup.PopupEntity(Loc.GetString("imperial-plumbing-linked", ("receiver", receiver)), ent, args.User);
    }

    #endregion
}
