using System.Linq;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.Icemoon;

public enum IcemoonRaptorStage : byte
{
    Baby,
    Young,
    Adult,
}

/// <summary>
/// mob/living/basic/raptor: ездовые рапторы семи окрасов. Птенец растёт сам, подросток — от мяса,
/// двое приручённых взрослых рядом откладывают яйцо, окрас потомства — по таблице скрещиваний TG.
/// </summary>
[RegisterComponent]
public sealed partial class IcemoonRaptorComponent : Component
{
    [DataField(required: true)]
    public string Color = "red";

    [DataField]
    public IcemoonRaptorStage Stage = IcemoonRaptorStage.Adult;

    /// <summary>white: лечит раненых сородичей и хозяина.</summary>
    [DataField]
    public float HealAmount;

    public float Growth;
    public TimeSpan NextTick;
    public TimeSpan NextBreed;

    [DataField]
    public TimeSpan BreedDelay = TimeSpan.FromMinutes(3);

    [DataField]
    public TimeSpan TickDelay = TimeSpan.FromSeconds(1);

    [DataField]
    public float BreedRange = 1.5f;

    [DataField]
    public float HealFriendsRange = 2f;

    [DataField]
    public float UpdateChance = 0.8f;
}

/// <summary>raptor_egg: тёплое яйцо вылупляется через ~2 минуты, если лежит на земле.</summary>
[RegisterComponent]
public sealed partial class IcemoonRaptorEggComponent : Component
{
    [DataField]
    public string ChildColor = "red";

    public float Growth;
}

public sealed class IcemoonRaptorSystem : EntitySystem
{
    public static readonly string[] Colors = { "red", "purple", "green", "white", "yellow", "blue", "black" };

    // raptor_color/guaranteed_crossbreeds.
    private static readonly Dictionary<(string, string), string> Crossbreeds = new()
    {
        { ("red", "green"), "yellow" },
        { ("red", "blue"), "purple" },
        { ("purple", "green"), "white" },
        { ("purple", "yellow"), "blue" },
        { ("green", "purple"), "white" },
        { ("green", "red"), "yellow" },
        { ("white", "blue"), "green" },
    };

    private const int MaxPopulation = 64;
    private const float GrowthRequired = 100f;
    private const float MeatGrowth = 15f;

    private static readonly ProtoId<TagPrototype> MeatTag = "Meat";

    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly IcemoonCreaturesSystem _creatures = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly MetaDataSystem _meta = default!;

    private static readonly EntProtoId ImperialRaptorEgg = "ImperialRaptorEgg";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IcemoonRaptorComponent, InteractUsingEvent>(OnFeed, after: new[] { typeof(IcemoonCreaturesSystem) });
        SubscribeLocalEvent<IcemoonRaptorComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<IcemoonRaptorEggComponent, ExaminedEvent>(OnEggExamined);
    }

    public static string Proto(string color, IcemoonRaptorStage stage)
    {
        var name = char.ToUpperInvariant(color[0]) + color[1..];
        return stage switch
        {
            IcemoonRaptorStage.Baby => $"MobImperialRaptorBaby{name}",
            IcemoonRaptorStage.Young => $"MobImperialRaptorYoung{name}",
            _ => $"MobImperialRaptor{name}",
        };
    }

    /// <summary>on_eat: приручённый подросток растёт от мяса.</summary>
    private void OnFeed(Entity<IcemoonRaptorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Stage != IcemoonRaptorStage.Young || !HasComp<IcemoonTamedComponent>(ent) ||
            !_tag.HasTag(args.Used, MeatTag) || !_mobState.IsAlive(ent))
            return;
        args.Handled = true;

        QueueDel(args.Used);
        _popup.PopupEntity(Loc.GetString("icemoon-tame-eats", ("mob", ent.Owner), ("food", args.Used)), ent);
        ent.Comp.Growth += MeatGrowth;
        if (ent.Comp.Growth >= GrowthRequired)
            Grow(ent);
    }

    private void OnExamined(Entity<IcemoonRaptorComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString($"icemoon-raptor-desc-{ent.Comp.Color}"));
    }

    private void OnEggExamined(Entity<IcemoonRaptorEggComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Growth >= GrowthRequired * 0.8f)
            args.PushMarkup(Loc.GetString("icemoon-raptor-egg-shaking"));
    }

    /// <summary>change_growth_stage: птенец → подросток → взрослый, хозяин сохраняется.</summary>
    private void Grow(Entity<IcemoonRaptorComponent> ent)
    {
        var next = ent.Comp.Stage == IcemoonRaptorStage.Baby ? IcemoonRaptorStage.Young : IcemoonRaptorStage.Adult;
        var grown = Spawn(Proto(ent.Comp.Color, next), Transform(ent).Coordinates);
        _popup.PopupEntity(Loc.GetString("icemoon-raptor-grows", ("mob", grown)), grown, PopupType.Medium);

        if (TryComp<IcemoonTamedComponent>(ent, out var tamed) && !TerminatingOrDeleted(tamed.OwnerEntity) &&
            TryComp<IcemoonTameableComponent>(grown, out var tameable))
        {
            _creatures.Tame((grown, tameable), tamed.OwnerEntity);
        }

        QueueDel(ent);
    }

    private int Population()
    {
        var count = 0;
        var query = EntityQueryEnumerator<IcemoonRaptorComponent>();
        while (query.MoveNext(out _, out _))
            count++;
        return count;
    }

    /// <summary>get_child_color: тот же окрас, гарантированное скрещивание или случайный (чёрный — 1 из 150).</summary>
    private string ChildColor(string a, string b)
    {
        if (a == b)
            return a;
        if (Crossbreeds.TryGetValue((a, b), out var cross) || Crossbreeds.TryGetValue((b, a), out cross))
            return cross;

        var weights = Colors.ToDictionary(c => c, c => c == "black" ? 1f : 33f);
        var roll = _random.NextFloat() * weights.Values.Sum();
        foreach (var (color, weight) in weights)
        {
            roll -= weight;
            if (roll <= 0)
                return color;
        }
        return a;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var raptors = EntityQueryEnumerator<IcemoonRaptorComponent>();
        var toGrow = new List<Entity<IcemoonRaptorComponent>>();
        while (raptors.MoveNext(out var uid, out var raptor))
        {
            if (now < raptor.NextTick || !_mobState.IsAlive(uid))
                continue;
            raptor.NextTick = now + raptor.TickDelay;

            // Life(): птенец подрастает сам (80% в секунду по 0.8–1.2).
            if (raptor.Stage == IcemoonRaptorStage.Baby && _random.Prob(raptor.UpdateChance))
            {
                raptor.Growth += _random.NextFloat(0.8f, 1.2f);
                if (raptor.Growth >= GrowthRequired)
                    toGrow.Add((uid, raptor));
            }

            if (raptor.HealAmount > 0)
                HealFriends((uid, raptor));

            if (raptor.Stage == IcemoonRaptorStage.Adult && now >= raptor.NextBreed)
                TryBreed((uid, raptor), now);
        }

        foreach (var raptor in toGrow)
            Grow(raptor);

        var eggs = EntityQueryEnumerator<IcemoonRaptorEggComponent, TransformComponent>();
        var hatch = new List<(EntityUid, string)>();
        while (eggs.MoveNext(out var uid, out var egg, out var xform))
        {
            if (_container.IsEntityInContainer(uid) || xform.GridUid == null)
                continue;
            egg.Growth += _random.NextFloat(0.8f, 1.2f) * frameTime * 0.75f;
            if (egg.Growth >= GrowthRequired && Population() < MaxPopulation)
                hatch.Add((uid, egg.ChildColor));
        }

        foreach (var (egg, color) in hatch)
        {
            _popup.PopupEntity(Loc.GetString("icemoon-raptor-egg-hatch"), egg, PopupType.Medium);
            Spawn(Proto(color, IcemoonRaptorStage.Baby), Transform(egg).Coordinates);
            QueueDel(egg);
        }
    }

    /// <summary>component/breed: два приручённых взрослых рядом откладывают яйцо раз в 3 минуты.</summary>
    private void TryBreed(Entity<IcemoonRaptorComponent> ent, TimeSpan now)
    {
        if (!HasComp<IcemoonTamedComponent>(ent))
            return;

        foreach (var other in _lookup.GetEntitiesInRange<IcemoonRaptorComponent>(Transform(ent).Coordinates, ent.Comp.BreedRange))
        {
            if (other.Owner == ent.Owner || other.Comp.Stage != IcemoonRaptorStage.Adult || now < other.Comp.NextBreed ||
                !HasComp<IcemoonTamedComponent>(other) || !_mobState.IsAlive(other))
                continue;

            ent.Comp.NextBreed = other.Comp.NextBreed = now + ent.Comp.BreedDelay;
            if (Population() >= MaxPopulation)
                return;

            var egg = Spawn(ImperialRaptorEgg, Transform(ent).Coordinates);
            Comp<IcemoonRaptorEggComponent>(egg).ChildColor = ChildColor(ent.Comp.Color, other.Comp.Color);
            _popup.PopupEntity(Loc.GetString("icemoon-raptor-egg-laid", ("mob", ent.Owner)), ent, PopupType.Medium);
            return;
        }
    }

    /// <summary>raptor_color/white: лечит раненых рапторов и своего хозяина рядом.</summary>
    private void HealFriends(Entity<IcemoonRaptorComponent> ent)
    {
        var owner = CompOrNull<IcemoonTamedComponent>(ent)?.OwnerEntity;
        foreach (var target in _lookup.GetEntitiesInRange<DamageableComponent>(Transform(ent).Coordinates, ent.Comp.HealFriendsRange))
        {
            if (target.Owner == ent.Owner || (!HasComp<IcemoonRaptorComponent>(target) && target.Owner != owner))
                continue;
            if (_damageable.GetTotalDamage(target.AsNullable()) <= 0 || !_mobState.IsAlive(target))
                continue;
            _damageable.HealEvenly(target.Owner, ent.Comp.HealAmount / 5f, "Brute");
            _damageable.HealEvenly(target.Owner, ent.Comp.HealAmount / 5f, "Burn");
        }
    }
}
