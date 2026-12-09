using System.Linq;
using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server.Imperial.Genetics;
using Content.Server.StationEvents.Events;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking.Components;
using Content.Shared.Humanoid;
using Content.Shared.Imperial.Genetics;
using Content.Shared.Imperial.Genetics.Components;
using Content.Shared.Imperial.Genetics.Prototypes;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Imperial.StationTraits.Events;

/// <summary>
/// /datum/round_event/carp_migration: стая карпов у станции. В SS14 нет точек появления карпов, поэтому стая
/// появляется в космосе в 15–25 клетках от края станции и плывёт к случайной клетке станции.
/// </summary>
[RegisterComponent]
public sealed partial class ImperialCarpMigrationRuleComponent : Component
{
    [DataField]
    public EntProtoId Carp = "MobCarp";

    /// <summary>boss_type: мегакарп (у нас — акула), 5% вместо обычного.</summary>
    [DataField]
    public EntProtoId Boss = "MobShark";

    [DataField]
    public float BossChance = 0.05f;

    [DataField]
    public int MinCarp = 8;

    [DataField]
    public int MaxCarp = 15;

    [DataField]
    public int Groups = 3;
}

/// <summary>/datum/weather/rad_storm: все вне техтоннелей и шаттлов облучены и мутируют.</summary>
[RegisterComponent]
public sealed partial class ImperialRadiationStormRuleComponent : Component
{
    [DataField]
    public TimeSpan TickRate = TimeSpan.FromSeconds(2);

    /// <summary>mutate_chance.</summary>
    [DataField]
    public float MutateChance = 0.4f;

    /// <summary>negative_mutation_chance.</summary>
    [DataField]
    public float NegativeChance = 0.9f;

    /// <summary>Облучение за тик вне укрытия.</summary>
    [DataField]
    public float Radiation = 0.5f;

    [DataField]
    public ProtoId<DamageTypePrototype> RadiationType = "Radiation";

    [DataField]
    public LocId WeatherMessage = "imperial-radstorm-weather";

    [ViewVariables]
    public TimeSpan NextTick;

    [ViewVariables]
    public HashSet<EntityUid> Warned = new();

    [DataField]
    public float ActiveTickChance = 0.5f;
}

public sealed class ImperialCarpMigrationRule : StationEventSystem<ImperialCarpMigrationRuleComponent>
{
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;

    protected override void Started(EntityUid uid, ImperialCarpMigrationRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);
        var grids = _places.StationGrids();
        if (grids.Count == 0)
            return;
        var grid = RobustRandom.Pick(grids);
        var xform = Transform(grid);
        var box = Comp<MapGridComponent>(grid).LocalAABB;
        var center = _xform.GetWorldPosition(xform) + box.Center;
        var radius = Math.Max(box.Width, box.Height) / 2f;

        var total = RobustRandom.Next(comp.MinCarp, comp.MaxCarp + 1);
        for (var g = 0; g < comp.Groups; g++)
        {
            var angle = RobustRandom.NextAngle();
            var spot = center + angle.ToVec() * (radius + RobustRandom.NextFloat(15f, 25f));
            for (var i = 0; i < total / comp.Groups; i++)
            {
                var proto = RobustRandom.Prob(comp.BossChance) ? comp.Boss : comp.Carp;
                Spawn(proto, new MapCoordinates(spot + RobustRandom.NextVector2(2f), xform.MapID));
            }
        }
    }
}

public sealed class ImperialRadiationStormRule : StationEventSystem<ImperialRadiationStormRuleComponent>
{
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly GeneticsSystem _genetics = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    protected override void ActiveTick(EntityUid uid, ImperialRadiationStormRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        if (Timing.CurTime < comp.NextTick)
            return;
        comp.NextTick = Timing.CurTime + comp.TickRate;

        var grids = _places.StationGrids();
        var radiation = new DamageSpecifier(PrototypeManager.Index(comp.RadiationType), comp.Radiation);
        var mobs = EntityQueryEnumerator<HumanoidProfileComponent, MobStateComponent, TransformComponent>();
        while (mobs.MoveNext(out var mob, out _, out var state, out var xform))
        {
            // protected_areas: техтоннели и всё, что не станция (шаттлы, капсулы).
            if (xform.GridUid is not { } grid || !grids.Contains(grid) || _mobState.IsDead(mob, state))
                continue;
            if (_places.RoomOf(mob) is { Maintenance: true })
                continue;

            if (comp.Warned.Add(mob))
                _popup.PopupEntity(Loc.GetString(comp.WeatherMessage), mob, mob, PopupType.LargeCaution);
            _damage.TryChangeDamage(mob, radiation);

            if (!RobustRandom.Prob(comp.MutateChance) || !RobustRandom.Prob(comp.ActiveTickChance))
                continue;
            Mutate(mob, RobustRandom.Prob(comp.NegativeChance));
        }
    }

    /// <summary>do_mutate: easy_random_mutate(NEGATIVE + MINOR_NEGATIVE) или easy_random_mutate(POSITIVE).</summary>
    private void Mutate(EntityUid mob, bool negative)
    {
        var options = PrototypeManager.EnumeratePrototypes<GeneticMutationPrototype>()
            .Where(m => negative
                ? m.Quality is MutationQuality.Negative or MutationQuality.MinorNegative
                : m.Quality == MutationQuality.Positive)
            .Where(m => !_genetics.HasMutation(mob, m.ID))
            .ToList();
        if (options.Count == 0)
            return;
        _genetics.TryActivate(mob, RobustRandom.Pick(options).ID, MutationSource.Mutator);
    }
}

/// <summary>
/// Особенность сама запускает своё событие (нашествие карпов, радиационные бури): в нашей сборке эти события TG
/// не стоят в общих таблицах случайных событий, поэтому учащение TG превращается в собственное расписание.
/// </summary>
[RegisterComponent]
public sealed partial class ImperialTraitScheduledEventComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Event;

    /// <summary>earliest_start: не раньше этого от начала смены.</summary>
    [DataField]
    public TimeSpan FirstMin = TimeSpan.FromMinutes(5);

    [DataField]
    public TimeSpan FirstMax = TimeSpan.FromMinutes(15);

    [DataField]
    public TimeSpan IntervalMin = TimeSpan.FromMinutes(10);

    [DataField]
    public TimeSpan IntervalMax = TimeSpan.FromMinutes(25);

    /// <summary>max_occurrences.</summary>
    [DataField]
    public int Max = 6;

    [ViewVariables]
    public TimeSpan? Next;

    [ViewVariables]
    public int Count;
}

public sealed class ImperialTraitScheduledEventSystem : Content.Server.GameTicking.Rules.GameRuleSystem<ImperialTraitScheduledEventComponent>
{
    protected override void Started(EntityUid uid, ImperialTraitScheduledEventComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        comp.Next = Timing.CurTime + RobustRandom.Next(comp.FirstMin, comp.FirstMax);
    }

    protected override void ActiveTick(EntityUid uid, ImperialTraitScheduledEventComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        if (comp.Next is not { } next || Timing.CurTime < next || comp.Count >= comp.Max)
            return;
        comp.Count++;
        comp.Next = Timing.CurTime + RobustRandom.Next(comp.IntervalMin, comp.IntervalMax);
        GameTicker.StartGameRule(comp.Event);
    }
}
