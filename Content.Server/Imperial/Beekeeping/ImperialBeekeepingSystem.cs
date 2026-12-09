using System.Linq;
using Content.Server.Atmos.Components;
using Content.Server.Botany.Components;
using Content.Server.Botany.Systems;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Destructible;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Imperial.Beekeeping;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.FixedPoint;

namespace Content.Server.Imperial.Beekeeping;

/// <summary>
/// Пчеловодство TG (code/modules/hydroponics/beekeeping и mob/living/basic/farm_animals/bee):
/// ульи с рамками и сотами, королева, рабочие пчёлы опыляют лотки и жалят чужаков у улья,
/// дымарь успокаивает пчёл, маточное молочко делит королеву.
/// </summary>
public sealed class ImperialBeekeepingSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly ExamineSystemShared _examine = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly MetaDataSystem _meta = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly NPCSystem _npc = default!;
    [Dependency] private readonly NpcFactionSystem _faction = default!;
    [Dependency] private readonly PlantHolderSystem _plantHolder = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedBloodstreamSystem _bloodstream = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private static readonly EntProtoId BeeProto = "ImperialBee";
    private static readonly EntProtoId QueenProto = "ImperialBeeQueen";
    private static readonly EntProtoId QueenItemProto = "ImperialQueenBeeItem";
    private static readonly EntProtoId FrameProto = "ImperialHoneyFrame";
    private static readonly EntProtoId HoneycombProto = "ImperialHoneycomb";
    private static readonly EntProtoId BeeCorpseProto = "ImperialBeeCorpse";
    private static readonly ProtoId<ReagentPrototype> RoyalJelly = "ImperialRoyalBeeJelly";
    /// <summary>/obj/item/food/grown/cannabis: топливо дымаря.</summary>
    private static readonly HashSet<string> SmokerFuel = new() { "LeavesCannabis", "LeavesCannabisDried", "LeavesCannabisRainbow", "LeavesCannabisRainbowDried" };
    private static readonly SoundSpecifier SmokeSound = new SoundPathSpecifier("/Audio/Effects/spray2.ogg");
    private static readonly SoundSpecifier ToggleSound = new SoundPathSpecifier("/Audio/Effects/lightburn.ogg");

    /// <summary>
    /// Координаты цели в blackboard не удаляются: HTN строит план асинхронно, и MoveToOperator упал бы без ключа.
    /// Есть ли цель — отдельный флаг для условия ветки.
    /// </summary>
    private const string TargetKey = "ImperialBeeTarget";
    private const string HasTargetKey = "ImperialBeeHasTarget";

    /// <summary>BEES_RATIO, BEE_PROB_NEW_BEE, BEE_RESOURCE_HONEYCOMB_COST, BEE_RESOURCE_NEW_BEE_COST.</summary>
    private const float BeesRatio = 0.5f;
    private const float NewBeeChance = 0.2f;
    private const int HoneycombCost = 100;
    private const int NewBeeCost = 50;

    /// <summary>BEE_TRAY_RECENT_VISIT, AGGRO_DISTANCE_FROM_HIVE.</summary>
    private static readonly TimeSpan TrayRecentVisit = TimeSpan.FromSeconds(20);
    private const float AggroDistanceFromHive = 2f;
    private const float VisionRange = 9f;

    /// <summary>Лоток и улей — препятствия: пчела садится рядом, а не в ту же клетку.</summary>
    private const float ReachRange = 1.6f;

    /// <summary>enter_exit_home: шансы в секунду вернуться и вылететь (у королевы свои).</summary>
    private const float WorkerFlyback = 0.15f;
    private const float WorkerExit = 0.35f;
    private const float QueenFlyback = 0.85f;
    private const float QueenExit = 0.05f;

    private readonly Dictionary<EntityUid, TimeSpan> _recentTrays = new();

    private static readonly ProtoId<SpeciesPrototype> DionaSpecies = "Diona";
    private static readonly EntProtoId ImperialBeeSmokePuff = "ImperialBeeSmokePuff";

    private static readonly FixedPoint2 SetHoneyReagentQuantity = 5;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ImperialBeeComponent, MapInitEvent>(OnBeeMapInit);
        SubscribeLocalEvent<ImperialBeeComponent, MobStateChangedEvent>(OnBeeState);
        SubscribeLocalEvent<ImperialBeeComponent, MeleeHitEvent>(OnBeeHit);
        SubscribeLocalEvent<ImperialBeeComponent, ExaminedEvent>(OnBeeExamined);
        SubscribeLocalEvent<ImperialBeeComponent, ComponentShutdown>(OnBeeShutdown);

        SubscribeLocalEvent<ImperialApiaryComponent, MapInitEvent>(OnApiaryMapInit);
        SubscribeLocalEvent<ImperialApiaryComponent, InteractUsingEvent>(OnApiaryInteractUsing);
        SubscribeLocalEvent<ImperialApiaryComponent, ActivateInWorldEvent>(OnApiaryActivate);
        SubscribeLocalEvent<ImperialApiaryComponent, GetVerbsEvent<AlternativeVerb>>(OnApiaryVerbs);
        SubscribeLocalEvent<ImperialApiaryComponent, ExaminedEvent>(OnApiaryExamined);
        SubscribeLocalEvent<ImperialApiaryComponent, DestructionEventArgs>(OnApiaryDestroyed);

        SubscribeLocalEvent<ImperialQueenBeeItemComponent, InteractUsingEvent>(OnQueenItemInteract);

        SubscribeLocalEvent<ImperialBeeSmokerComponent, UseInHandEvent>(OnSmokerUse);
        SubscribeLocalEvent<ImperialBeeSmokerComponent, AfterInteractEvent>(OnSmokerAfterInteract);
        SubscribeLocalEvent<ImperialBeeSmokerComponent, InteractUsingEvent>(OnSmokerRefuel);
        SubscribeLocalEvent<ImperialBeeSmokerComponent, ExaminedEvent>(OnSmokerExamined);
    }

    #region Пчела

    private void OnBeeMapInit(Entity<ImperialBeeComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextThink = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(0f, 1f));
        if (ent.Comp.RandomToxin)
            AssignReagent(ent, RandomToxin());
        else
            UpdateBeeName(ent);
    }

    /// <summary>assign_reagent(): жало с реагентом, имя и цвет полосок.</summary>
    public void AssignReagent(Entity<ImperialBeeComponent> bee, ProtoId<ReagentPrototype>? reagent)
    {
        bee.Comp.Reagent = reagent;
        bee.Comp.Color = reagent != null && _proto.TryIndex(reagent.Value, out var proto)
            ? proto.SubstanceColor.WithAlpha(1f)
            : Color.FromHex("#e5e500");
        Dirty(bee);
        UpdateBeeName(bee);
    }

    private void UpdateBeeName(Entity<ImperialBeeComponent> bee)
    {
        var baseName = Loc.GetString(bee.Comp.Queen ? "imperial-bee-queen-name" : "imperial-bee-name");
        _meta.SetEntityName(bee, bee.Comp.Reagent != null && _proto.TryIndex(bee.Comp.Reagent.Value, out var reagent)
            ? $"{baseName} ({reagent.LocalizedName})"
            : baseName);
    }

    private ProtoId<ReagentPrototype>? RandomToxin()
    {
        var toxins = _proto.EnumeratePrototypes<ReagentPrototype>().Where(r => r.Group == "Toxins" && !r.Abstract).ToList();
        return toxins.Count == 0 ? null : _random.Pick(toxins).ID;
    }

    /// <summary>/datum/element/venomous: жало впрыскивает 1–5 единиц реагента.</summary>
    private void OnBeeHit(Entity<ImperialBeeComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || ent.Comp.Reagent is not { } reagent)
            return;

        foreach (var hit in args.HitEntities)
        {
            var solution = new Solution(reagent, _random.Next(1, 6));
            _bloodstream.TryAddToBloodstream(hit, solution);
        }
    }

    private void OnBeeExamined(Entity<ImperialBeeComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Home == null)
            args.PushMarkup(Loc.GetString("imperial-bee-homeless"));
    }

    /// <summary>death(): с пчелы остаётся тельце.</summary>
    private void OnBeeState(Entity<ImperialBeeComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;
        if (!_container.IsEntityInContainer(ent))
            Spawn(BeeCorpseProto, Transform(ent).Coordinates);
        QueueDel(ent);
    }

    private void OnBeeShutdown(Entity<ImperialBeeComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Home is not { } home || !TryComp<ImperialApiaryComponent>(home, out var apiary))
            return;
        apiary.Bees.Remove(ent);
        if (apiary.Queen == ent.Owner)
            apiary.Queen = null;
    }

    /// <summary>bee_friendly(): плотные шляпа и костюм (THICKMATERIAL) или растение-диона.</summary>
    public bool BeeFriendly(EntityUid mob)
    {
        if (TryComp<HumanoidProfileComponent>(mob, out var humanoid) && humanoid.Species == DionaSpecies)
            return true;
        if (HasComp<ImperialBeeComponent>(mob))
            return true;

        return _inventory.TryGetSlotEntity(mob, "head", out var head) && Thick(head.Value)
               && _inventory.TryGetSlotEntity(mob, "outerClothing", out var suit) && Thick(suit.Value);
    }

    private bool Thick(EntityUid item) => HasComp<ImperialBeeProofComponent>(item) || HasComp<PressureProtectionComponent>(item);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var bees = EntityQueryEnumerator<ImperialBeeComponent>();
        while (bees.MoveNext(out var uid, out var bee))
        {
            if (now < bee.NextThink)
                continue;
            bee.NextThink = now + bee.ThinkDelay;
            if (!_mobState.IsAlive(uid))
                continue;
            Think((uid, bee));
        }

        var apiaries = EntityQueryEnumerator<ImperialApiaryComponent>();
        while (apiaries.MoveNext(out var uid, out var apiary))
        {
            if (now < apiary.NextProcess)
                continue;
            apiary.NextProcess = now + apiary.ProcessDelay;
            ProcessApiary((uid, apiary));
        }

        var smokers = EntityQueryEnumerator<ImperialBeeSmokerComponent>();
        while (smokers.MoveNext(out var uid, out var smoker))
        {
            if (!smoker.Active || now < smoker.NextBurn)
                continue;
            smoker.NextBurn = now + smoker.BurnDelay;
            smoker.Fuel -= 1;
            if (smoker.Fuel <= 0)
            {
                smoker.Fuel = 0;
                SetSmoker((uid, smoker), false);
            }
            Dirty(uid, smoker);
        }
    }

    /// <summary>Планировщик ai_controller/basic_controller/bee раз в секунду.</summary>
    private void Think(Entity<ImperialBeeComponent> bee)
    {
        var home = bee.Comp.Home is { } h && !TerminatingOrDeleted(h) && TryComp<ImperialApiaryComponent>(h, out var apiaryComp)
            ? (Entity<ImperialApiaryComponent>?) (h, apiaryComp)
            : null;
        if (home == null)
            bee.Comp.Home = null;

        // Внутри улья: только вылет.
        if (home is { } inside && _container.TryGetContainingContainer(bee.Owner, out var container) && container.Owner == inside.Owner)
        {
            if (_random.Prob(bee.Comp.Queen ? QueenExit : WorkerExit))
                ExitHive(bee, inside);
            return;
        }

        if (_container.IsEntityInContainer(bee))
            return;

        // find_valid_home: бездомная пчела ищет подходящий улей.
        if (home == null && bee.Comp.Target == null)
        {
            if (FindHive(bee) is { } hive)
                SetTarget(bee, hive);
        }

        if (bee.Comp.Target is { } target)
        {
            if (TerminatingOrDeleted(target))
            {
                ClearTarget(bee);
            }
            else if (_transform.InRange(Transform(bee).Coordinates, Transform(target).Coordinates, ReachRange))
            {
                ClearTarget(bee);
                ReachTarget(bee, target);
                return;
            }
            else
            {
                SetBlackboard(bee, target);
            }
        }
        else if (home is { } homeHive && _random.Prob(bee.Comp.Queen ? QueenFlyback : WorkerFlyback))
        {
            // enter_exit_home: вернуться домой.
            SetTarget(bee, homeHive);
        }
        else if (!bee.Comp.Queen && _timing.CurTime >= bee.Comp.NextPollinateSearch)
        {
            // find_and_hunt_target/pollinate: каждые 10 секунд, 85% шанс; опыляют и бездомные пчёлы.
            bee.Comp.NextPollinateSearch = _timing.CurTime + bee.Comp.PollinateSearchDelay;
            if (_random.Prob(bee.Comp.ThinkChance) && FindTray(bee) is { } tray)
                SetTarget(bee, tray);
        }

        UpdateAggression(bee, home);
    }

    private void SetTarget(Entity<ImperialBeeComponent> bee, EntityUid target)
    {
        bee.Comp.Target = target;
        SetBlackboard(bee, target);
    }

    private void SetBlackboard(Entity<ImperialBeeComponent> bee, EntityUid target)
    {
        if (!TryComp<HTNComponent>(bee, out var htn))
            return;
        htn.Blackboard.SetValue(TargetKey, Transform(target).Coordinates);
        htn.Blackboard.SetValue(HasTargetKey, true);
    }

    private void ClearTarget(Entity<ImperialBeeComponent> bee)
    {
        bee.Comp.Target = null;
        if (TryComp<HTNComponent>(bee, out var htn))
            htn.Blackboard.SetValue(HasTargetKey, false);
    }

    /// <summary>handle_habitation() и pollinate() по прибытии.</summary>
    private void ReachTarget(Entity<ImperialBeeComponent> bee, EntityUid target)
    {
        if (TryComp<ImperialApiaryComponent>(target, out var apiary))
        {
            if (bee.Comp.Home == target)
            {
                EnterHive(bee, (target, apiary));
                return;
            }

            if (bee.Comp.Home == null && Habitable((target, apiary), bee) && !(bee.Comp.Queen && apiary.Queen != null))
            {
                bee.Comp.Home = target;
                apiary.Bees.Add(bee);
                if (bee.Comp.Queen)
                    apiary.Queen = bee;
            }
            return;
        }

        if (TryComp<PlantHolderComponent>(target, out var plant))
            Pollinate(bee, (target, plant));
    }

    private void EnterHive(Entity<ImperialBeeComponent> bee, Entity<ImperialApiaryComponent> hive)
    {
        // Забыть, кого жалили.
        if (TryComp<FactionExceptionComponent>(bee, out var exception))
        {
            foreach (var hostile in exception.Hostiles.ToList())
                _faction.DeAggroEntity((bee, exception), hostile);
        }

        if (!_container.Insert(bee.Owner, _container.EnsureContainer<Container>(hive, ImperialApiaryComponent.BeesContainer)))
            return;
        if (TryComp<HTNComponent>(bee, out var htn))
            _npc.SleepNPC(bee, htn);
    }

    private void ExitHive(Entity<ImperialBeeComponent> bee, Entity<ImperialApiaryComponent> hive)
    {
        _container.Remove(bee.Owner, _container.EnsureContainer<Container>(hive, ImperialApiaryComponent.BeesContainer),
            destination: Transform(hive).Coordinates);
        if (TryComp<HTNComponent>(bee, out var htn))
            _npc.WakeNPC(bee, htn);
    }

    /// <summary>habitable(): та же королева по реагенту и есть место.</summary>
    private bool Habitable(Entity<ImperialApiaryComponent> hive, Entity<ImperialBeeComponent> bee)
    {
        if (Incompatible(bee.Comp, hive.Comp.Queen))
            return false;
        return hive.Comp.Bees.Count < MaxBees(hive);
    }

    private bool Incompatible(ImperialBeeComponent bee, EntityUid? queen)
    {
        return queen != null && TryComp<ImperialBeeComponent>(queen, out var ruler) && ruler.Reagent != bee.Reagent;
    }

    private EntityUid? FindHive(Entity<ImperialBeeComponent> bee)
    {
        var candidates = new List<EntityUid>();
        foreach (var hive in _lookup.GetEntitiesInRange<ImperialApiaryComponent>(Transform(bee).Coordinates, VisionRange))
        {
            if (Habitable(hive, bee) && _examine.InRangeUnOccluded(bee, hive, VisionRange))
                candidates.Add(hive);
        }
        return candidates.Count == 0 ? null : _random.Pick(candidates);
    }

    /// <summary>can_bee_pollinate(): живое растение, давно не опылённое.</summary>
    private EntityUid? FindTray(Entity<ImperialBeeComponent> bee)
    {
        var now = _timing.CurTime;
        var candidates = new List<EntityUid>();
        foreach (var tray in _lookup.GetEntitiesInRange<PlantHolderComponent>(Transform(bee).Coordinates, bee.Comp.FindTrayRange))
        {
            if (tray.Comp.Seed == null || tray.Comp.Dead)
                continue;
            if (_recentTrays.TryGetValue(tray, out var visited) && now < visited + TrayRecentVisit)
                continue;
            if (_examine.InRangeUnOccluded(bee, tray, bee.Comp.FindTrayRange))
                candidates.Add(tray);
        }
        return candidates.Count == 0 ? null : _random.Pick(candidates);
    }

    /// <summary>pollinate(): здоровье растения, меньше вредителей, больше урожая и силы, ресурсы улью.</summary>
    private void Pollinate(Entity<ImperialBeeComponent> bee, Entity<PlantHolderComponent> tray)
    {
        if (tray.Comp.Seed == null || tray.Comp.Dead)
            return;
        var now = _timing.CurTime;
        if (_recentTrays.TryGetValue(tray, out var visited) && now < visited + TrayRecentVisit)
            return;
        _recentTrays[tray] = now;

        // growth = health пчелы: рой 10 единиц.
        const float growth = 10f;

        tray.Comp.Health += growth * 0.5f;
        if (_random.Prob(bee.Comp.PollinateChance))
            tray.Comp.PestLevel = Math.Max(0, tray.Comp.PestLevel - 10);

        var moreYield = _random.Prob(bee.Comp.PollinateChance);
        var morePotency = _random.Prob(bee.Comp.PollinateChance2);
        if (moreYield || morePotency)
            _plantHolder.EnsureUniqueSeed(tray, tray.Comp);
        if (moreYield && tray.Comp.Seed != null)
        {
            tray.Comp.Seed.Yield += 1;
            tray.Comp.YieldMod = 2;
        }
        if (morePotency && tray.Comp.Seed != null)
            tray.Comp.Seed.Potency += 1;
        _plantHolder.CheckHealth(tray, tray.Comp);

        if (bee.Comp.Home is { } home && TryComp<ImperialApiaryComponent>(home, out var apiary))
            apiary.Resources = Math.Min(apiary.Resources + (int) growth, 100);
    }

    /// <summary>
    /// targeting_strategy/basic/bee: пчёлы улья жалят тех, кто ближе 2 клеток к улью и без защиты;
    /// бездомные — любого без защиты рядом.
    /// </summary>
    private void UpdateAggression(Entity<ImperialBeeComponent> bee, Entity<ImperialApiaryComponent>? home)
    {
        if (!TryComp<FactionExceptionComponent>(bee, out var exception))
            return;

        var beeCoords = Transform(bee).Coordinates;
        foreach (var hostile in exception.Hostiles.ToList())
        {
            if (TerminatingOrDeleted(hostile) || !_mobState.IsAlive(hostile) || BeeFriendly(hostile)
                || home is { } h && !_transform.InRange(Transform(hostile).Coordinates, Transform(h).Coordinates, AggroDistanceFromHive + 3))
                _faction.DeAggroEntity((bee, exception), hostile);
        }

        if (bee.Comp.Queen)
            return;

        var center = home is { } hive ? Transform(hive).Coordinates : beeCoords;
        var radius = home != null ? AggroDistanceFromHive : 4f;
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(center, radius))
        {
            if (mob.Owner == bee.Owner || _faction.IsIgnored((bee, exception), mob))
                continue;
            if (!_mobState.IsAlive(mob) || BeeFriendly(mob) || !_examine.InRangeUnOccluded(bee, mob, VisionRange))
                continue;
            _faction.AggroEntity((bee, exception), mob.Owner);
        }
    }

    #endregion

    #region Улей

    /// <summary>beebox/premade: королева, рамки и рой внутри.</summary>
    private void OnApiaryMapInit(Entity<ImperialApiaryComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ent.Comp.ProcessDelay;
        if (!ent.Comp.Premade)
            return;

        var reagent = ent.Comp.RandomReagent ? RandomAnyReagent() : null;
        var frames = _container.EnsureContainer<Container>(ent, ImperialApiaryComponent.FramesContainer);
        for (var i = 0; i < ent.Comp.MaxFrames; i++)
            _container.Insert(Spawn(FrameProto, MapCoordinates.Nullspace), frames);

        SpawnInside(ent, QueenProto, reagent, true);
        var max = MaxBees(ent);
        for (var i = 0; i < max; i++)
            SpawnInside(ent, BeeProto, reagent, false);
    }

    private ProtoId<ReagentPrototype>? RandomAnyReagent()
    {
        var reagents = _proto.EnumeratePrototypes<ReagentPrototype>().Where(r => !r.Abstract).ToList();
        return reagents.Count == 0 ? null : _random.Pick(reagents).ID;
    }

    private EntityUid SpawnInside(Entity<ImperialApiaryComponent> hive, EntProtoId proto, ProtoId<ReagentPrototype>? reagent, bool queen)
    {
        var bee = Spawn(proto, Transform(hive).Coordinates);
        var comp = EnsureComp<ImperialBeeComponent>(bee);
        AssignReagent((bee, comp), reagent);
        comp.Home = hive;
        hive.Comp.Bees.Add(bee);
        if (queen)
            hive.Comp.Queen = bee;
        EnterHive((bee, comp), hive);
        return bee;
    }

    /// <summary>get_max_honeycomb(): сумма вместимости рамок.</summary>
    private int MaxHoneycomb(EntityUid hive)
    {
        if (!_container.TryGetContainer(hive, ImperialApiaryComponent.FramesContainer, out var frames))
            return 0;
        return frames.ContainedEntities.Sum(f => CompOrNull<ImperialHoneyFrameComponent>(f)?.Capacity ?? 0);
    }

    private int MaxBees(EntityUid hive) => (int) (MaxHoneycomb(hive) * BeesRatio);

    private int Honeycombs(EntityUid hive) =>
        _container.TryGetContainer(hive, ImperialApiaryComponent.CombsContainer, out var combs) ? combs.ContainedEntities.Count : 0;

    /// <summary>beebox/process(): соты за ресурсы и новые пчёлы.</summary>
    private void ProcessApiary(Entity<ImperialApiaryComponent> hive)
    {
        hive.Comp.Bees.RemoveWhere(b => TerminatingOrDeleted(b));
        if (hive.Comp.Queen is not { } queen || !TryComp<ImperialBeeComponent>(queen, out var queenBee))
        {
            hive.Comp.Queen = null;
            return;
        }

        if (hive.Comp.Resources >= HoneycombCost && Honeycombs(hive) < MaxHoneycomb(hive))
        {
            hive.Comp.Resources = Math.Max(hive.Comp.Resources - HoneycombCost, 0);
            var comb = Spawn(HoneycombProto, MapCoordinates.Nullspace);
            SetHoneyReagent(comb, queenBee.Reagent);
            _container.Insert(comb, _container.EnsureContainer<Container>(hive, ImperialApiaryComponent.CombsContainer));
        }

        if (hive.Comp.Bees.Count < MaxBees(hive))
        {
            // freebee: рабочие всегда есть.
            var freebee = hive.Comp.Bees.Count <= 1;
            if (freebee || hive.Comp.Resources >= NewBeeCost && _random.Prob(NewBeeChance))
            {
                if (!freebee)
                    hive.Comp.Resources = Math.Max(hive.Comp.Resources - NewBeeCost, 0);
                var bee = Spawn(BeeProto, Transform(hive).Coordinates);
                var comp = EnsureComp<ImperialBeeComponent>(bee);
                AssignReagent((bee, comp), queenBee.Reagent);
                comp.Home = hive;
                hive.Comp.Bees.Add(bee);
            }
        }
    }

    /// <summary>honeycomb/set_reagent().</summary>
    private void SetHoneyReagent(EntityUid comb, ProtoId<ReagentPrototype>? reagent)
    {
        if (reagent == null || !_proto.TryIndex(reagent.Value, out var proto))
            return;

        if (_solutions.TryGetSolution(comb, "food", out var solution, out _))
            _solutions.TryAddReagent(solution.Value, reagent.Value, SetHoneyReagentQuantity);
        _meta.SetEntityName(comb, Loc.GetString("imperial-honeycomb-name-reagent", ("reagent", proto.LocalizedName)));
        var honey = EnsureComp<ImperialHoneycombComponent>(comb);
        honey.HoneyColor = proto.SubstanceColor.WithAlpha(1f);
        Dirty(comb, honey);
    }

    private void OnApiaryInteractUsing(Entity<ImperialApiaryComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<ImperialHoneyFrameComponent>(args.Used))
        {
            args.Handled = true;
            var frames = _container.EnsureContainer<Container>(ent, ImperialApiaryComponent.FramesContainer);
            if (frames.ContainedEntities.Count >= ent.Comp.MaxFrames)
            {
                _popup.PopupEntity(Loc.GetString("imperial-apiary-frames-full"), ent, args.User);
                return;
            }
            _container.Insert(args.Used, frames);
            _popup.PopupEntity(Loc.GetString("imperial-apiary-frame-added", ("user", args.User)), ent);
            return;
        }

        if (TryComp<ImperialQueenBeeItemComponent>(args.Used, out var queenItem))
        {
            args.Handled = true;
            if (ent.Comp.Queen != null)
            {
                _popup.PopupEntity(Loc.GetString("imperial-apiary-has-queen"), ent, args.User);
                return;
            }

            var reagent = queenItem.Reagent;
            QueueDel(args.Used);
            var queen = SpawnInside(ent, QueenProto, reagent, true);
            _popup.PopupEntity(Loc.GetString("imperial-apiary-queen-added", ("user", args.User), ("queen", queen)), ent);

            // Пчёлы с другим реагентом покидают улей.
            var relocated = 0;
            foreach (var worker in ent.Comp.Bees.ToList())
            {
                if (worker == queen || !TryComp<ImperialBeeComponent>(worker, out var workerBee) || workerBee.Reagent == reagent)
                    continue;
                ent.Comp.Bees.Remove(worker);
                workerBee.Home = null;
                if (_container.TryGetContainingContainer(worker, out var c) && c.Owner == ent.Owner)
                    ExitHive((worker, workerBee), ent);
                relocated++;
            }
            if (relocated > 0)
                _popup.PopupEntity(Loc.GetString("imperial-apiary-relocated"), ent, args.User, PopupType.MediumCaution);
        }
    }

    /// <summary>interact(): без защиты — пчёлы вылетают и жалят; с защитой — снять рамку с сотами.</summary>
    private void OnApiaryActivate(Entity<ImperialApiaryComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;

        if (!BeeFriendly(args.User))
        {
            Disturb(ent, args.User);
            return;
        }

        RemoveFrame(ent, args.User);
    }

    private void Disturb(Entity<ImperialApiaryComponent> hive, EntityUid user)
    {
        var any = false;
        foreach (var worker in hive.Comp.Bees.ToList())
        {
            if (!TryComp<ImperialBeeComponent>(worker, out var bee) || bee.Queen)
                continue;
            if (_container.TryGetContainingContainer(worker, out var c) && c.Owner == hive.Owner)
                ExitHive((worker, bee), hive);
            if (TryComp<FactionExceptionComponent>(worker, out var exception) && !_faction.IsIgnored((worker, exception), user))
                _faction.AggroEntity((worker, exception), user);
            any = true;
        }

        _popup.PopupEntity(Loc.GetString(any ? "imperial-apiary-disturb" : "imperial-apiary-disturb-none", ("user", user), ("hive", hive.Owner)),
            hive, any ? PopupType.MediumCaution : PopupType.Small);
    }

    /// <summary>«Honey Frame»: рамка в руку, соты с неё — на пол.</summary>
    private void RemoveFrame(Entity<ImperialApiaryComponent> hive, EntityUid user)
    {
        var frames = _container.EnsureContainer<Container>(hive, ImperialApiaryComponent.FramesContainer);
        if (frames.ContainedEntities.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("imperial-apiary-no-frames"), hive, user);
            return;
        }

        var frame = _random.Pick(frames.ContainedEntities);
        var capacity = CompOrNull<ImperialHoneyFrameComponent>(frame)?.Capacity ?? 0;
        _container.Remove(frame, frames);
        _hands.PickupOrDrop(user, frame);
        _popup.PopupEntity(Loc.GetString("imperial-apiary-frame-removed", ("user", user)), hive);

        var combs = _container.EnsureContainer<Container>(hive, ImperialApiaryComponent.CombsContainer);
        var fallen = 0;
        foreach (var comb in combs.ContainedEntities.ToList())
        {
            if (fallen >= capacity)
                break;
            _container.Remove(comb, combs, destination: Transform(hive).Coordinates);
            fallen++;
        }
        if (fallen > 0)
            _popup.PopupEntity(Loc.GetString("imperial-apiary-combs-scraped", ("user", user), ("count", fallen)), hive);
    }

    private void OnApiaryVerbs(Entity<ImperialApiaryComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !BeeFriendly(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("imperial-apiary-verb-frame"),
            Act = () => RemoveFrame(ent, user),
        });
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("imperial-apiary-verb-queen"),
            Act = () => RemoveQueen(ent, user),
        });
    }

    /// <summary>«Queen Bee»: королева уходит в руки.</summary>
    private void RemoveQueen(Entity<ImperialApiaryComponent> hive, EntityUid user)
    {
        if (hive.Comp.Queen is not { } queen || !TryComp<ImperialBeeComponent>(queen, out var bee)
            || !_container.TryGetContainingContainer(queen, out var container) || container.Owner != hive.Owner)
        {
            _popup.PopupEntity(Loc.GetString("imperial-apiary-no-queen-inside"), hive, user);
            return;
        }

        var item = Spawn(QueenItemProto, Transform(hive).Coordinates);
        var itemComp = EnsureComp<ImperialQueenBeeItemComponent>(item);
        itemComp.Reagent = bee.Reagent;
        Dirty(item, itemComp);
        UpdateQueenItemName((item, itemComp));

        hive.Comp.Bees.Remove(queen);
        hive.Comp.Queen = null;
        bee.Home = null;
        QueueDel(queen);
        _hands.PickupOrDrop(user, item);
        _popup.PopupEntity(Loc.GetString("imperial-apiary-queen-removed", ("user", user)), hive);
    }

    private void OnApiaryExamined(Entity<ImperialApiaryComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Queen == null)
            args.PushMarkup(Loc.GetString("imperial-apiary-examine-no-queen"));

        var halfBee = MaxBees(ent) * 0.5f;
        if (halfBee > 0 && ent.Comp.Bees.Count >= halfBee)
            args.PushMarkup(Loc.GetString("imperial-apiary-examine-buzz"));

        args.PushMarkup(Loc.GetString("imperial-apiary-examine-resources", ("value", ent.Comp.Resources), ("bee", ent.Comp.Resources * 2)));
        var combs = Honeycombs(ent);
        if (combs > 0)
            args.PushMarkup(Loc.GetString("imperial-apiary-examine-combs", ("count", combs)));
        if (combs >= MaxHoneycomb(ent))
            args.PushMarkup(Loc.GetString("imperial-apiary-examine-full"));
    }

    /// <summary>atom_deconstruct(): пчёлы остаются без дома.</summary>
    private void OnApiaryDestroyed(Entity<ImperialApiaryComponent> ent, ref DestructionEventArgs args)
    {
        foreach (var worker in ent.Comp.Bees.ToList())
        {
            if (!TryComp<ImperialBeeComponent>(worker, out var bee))
                continue;
            bee.Home = null;
            if (_container.TryGetContainingContainer(worker, out var c) && c.Owner == ent.Owner)
                ExitHive((worker, bee), ent);
        }
        ent.Comp.Bees.Clear();
        ent.Comp.Queen = null;
    }

    #endregion

    #region Королева в руках

    /// <summary>handle_needle(): маточное молочко делит королеву, иной реагент меняет её ДНК.</summary>
    private void OnQueenItemInteract(Entity<ImperialQueenBeeItemComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_solutions.TryGetSolution(args.Used, "injector", out var soln, out var solution))
            return;
        args.Handled = true;

        if (solution.GetTotalPrototypeQuantity(RoyalJelly) >= 5)
        {
            _solutions.RemoveReagent(soln.Value, RoyalJelly, ent.Comp.QueenItemInteractQuantity);
            var item = Spawn(QueenItemProto, Transform(args.User).Coordinates);
            var comp = EnsureComp<ImperialQueenBeeItemComponent>(item);
            comp.Reagent = ent.Comp.Reagent;
            Dirty(item, comp);
            UpdateQueenItemName((item, comp));
            _hands.PickupOrDrop(args.User, item);
            _popup.PopupEntity(Loc.GetString("imperial-queen-split", ("user", args.User), ("queen", ent.Owner)), ent);
            return;
        }

        if (solution.GetPrimaryReagentId() is not { } primary)
            return;

        var chemical = primary.Prototype;
        if (chemical == ent.Comp.Reagent?.Id)
        {
            _popup.PopupEntity(Loc.GetString("imperial-queen-same", ("queen", ent.Owner)), ent, args.User);
            return;
        }
        if (solution.GetTotalPrototypeQuantity(chemical) < 5)
        {
            _popup.PopupEntity(Loc.GetString("imperial-queen-not-enough"), ent, args.User);
            return;
        }

        _solutions.RemoveReagent(soln.Value, chemical, ent.Comp.QueenItemInteractQuantity);
        ent.Comp.Reagent = chemical;
        Dirty(ent);
        UpdateQueenItemName(ent);
        _popup.PopupEntity(Loc.GetString("imperial-queen-mutated", ("user", args.User), ("queen", ent.Owner),
            ("reagent", _proto.Index<ReagentPrototype>(chemical).LocalizedName)), ent, PopupType.MediumCaution);
    }

    private void UpdateQueenItemName(Entity<ImperialQueenBeeItemComponent> ent)
    {
        var baseName = Loc.GetString("imperial-bee-queen-name");
        _meta.SetEntityName(ent, ent.Comp.Reagent != null && _proto.TryIndex(ent.Comp.Reagent.Value, out var reagent)
            ? $"{baseName} ({reagent.LocalizedName})"
            : baseName);
    }

    #endregion

    #region Дымарь

    private void OnSmokerUse(Entity<ImperialBeeSmokerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (!ent.Comp.Active && ent.Comp.Fuel <= 0)
        {
            _popup.PopupEntity(Loc.GetString("imperial-smoker-no-fuel"), ent, args.User);
            return;
        }

        SetSmoker(ent, !ent.Comp.Active);
        _popup.PopupEntity(Loc.GetString(ent.Comp.Active ? "imperial-smoker-on" : "imperial-smoker-off"), ent, args.User);
    }

    private void SetSmoker(Entity<ImperialBeeSmokerComponent> ent, bool active)
    {
        ent.Comp.Active = active;
        ent.Comp.NextBurn = _timing.CurTime + ent.Comp.BurnDelay;
        _audio.PlayPvs(ToggleSound, ent);
        Dirty(ent);
    }

    /// <summary>interact_with_atom(): дым успокаивает пчёл на клетке и всех пчёл улья.</summary>
    private void OnSmokerAfterInteract(Entity<ImperialBeeSmokerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;
        if (args.Target is { } t && !HasComp<ImperialApiaryComponent>(t) && !HasComp<ImperialBeeComponent>(t))
            return;
        args.Handled = true;

        if (!ent.Comp.Active)
        {
            _popup.PopupEntity(Loc.GetString("imperial-smoker-not-active"), ent, args.User);
            return;
        }
        if (ent.Comp.Fuel < ent.Comp.UseCost)
        {
            _popup.PopupEntity(Loc.GetString("imperial-smoker-low-fuel"), ent, args.User);
            return;
        }

        ent.Comp.Fuel -= ent.Comp.UseCost;
        Dirty(ent);
        _audio.PlayPvs(SmokeSound, args.ClickLocation);
        Spawn(ImperialBeeSmokePuff, args.ClickLocation);

        var calmed = false;
        foreach (var bee in _lookup.GetEntitiesInRange<ImperialBeeComponent>(args.ClickLocation, ent.Comp.SmokerAfterInteractRange))
        {
            Befriend(bee, args.User);
            calmed = true;
        }

        if (args.Target is { } target && TryComp<ImperialApiaryComponent>(target, out var hive))
        {
            foreach (var worker in hive.Bees)
            {
                Befriend(worker, args.User);
                calmed = true;
            }
        }

        if (calmed)
            _popup.PopupEntity(Loc.GetString("imperial-smoker-calmed"), args.User, args.User);
    }

    /// <summary>befriend(): пчела больше не жалит этого человека.</summary>
    private void Befriend(EntityUid bee, EntityUid user)
    {
        if (!TryComp<FactionExceptionComponent>(bee, out var exception))
            return;
        _faction.DeAggroEntity((bee, exception), user);
        _faction.IgnoreEntity((bee, exception), user);
    }

    /// <summary>attackby(cannabis): конопля — топливо дымаря.</summary>
    private void OnSmokerRefuel(Entity<ImperialBeeSmokerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || MetaData(args.Used).EntityPrototype?.ID is not { } fuelId || !SmokerFuel.Contains(fuelId))
            return;
        args.Handled = true;

        if (ent.Comp.Fuel >= ent.Comp.MaxFuel)
        {
            _popup.PopupEntity(Loc.GetString("imperial-smoker-full"), ent, args.User);
            return;
        }

        ent.Comp.Fuel = Math.Min(ent.Comp.MaxFuel, ent.Comp.Fuel + 10);
        Dirty(ent);
        QueueDel(args.Used);
        _popup.PopupEntity(Loc.GetString("imperial-smoker-fueled"), ent, args.User);
    }

    private void OnSmokerExamined(Entity<ImperialBeeSmokerComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("imperial-smoker-examine", ("fuel", (int) ent.Comp.Fuel), ("max", (int) ent.Comp.MaxFuel)));
    }

    #endregion
}
