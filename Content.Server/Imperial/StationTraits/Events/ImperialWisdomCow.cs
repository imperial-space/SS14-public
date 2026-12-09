using System.Linq;
using System.Reflection;
using Content.Server.Chat.Systems;
using Content.Server.StationEvents.Events;
using Content.Shared.Animals;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.CombatMode;
using Content.Shared.Dataset;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking.Components;
using Content.Shared.Imperial.Fishing;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.StationTraits.Events;

/// <summary>/datum/round_event/wisdomcow: мудрая корова появляется в дыму где-то на станции.</summary>
[RegisterComponent]
public sealed partial class ImperialWisdomCowRuleComponent : Component
{
    [DataField]
    public EntProtoId Cow = "ImperialMobWisdomCow";

    [DataField]
    public EntProtoId Smoke = "ImperialTraitPoofSmoke";
}

/// <summary>
/// /mob/living/basic/cow/wisdom: изрекает мудрости, доится случайным реагентом, а мирное прикосновение передаёт
/// опыт навыка и корова исчезает. Из навыков TG у нас перенесена рыбалка — опыт идёт в неё.
/// </summary>
[RegisterComponent]
public sealed partial class ImperialWisdomCowComponent : Component
{
    /// <summary>granted_experience; отрицательный — «немудрая корова».</summary>
    [DataField]
    public float Experience = 500f;

    [DataField]
    public ProtoId<LocalizedDatasetPrototype> Wisdoms = "ImperialWisdoms";

    /// <summary>speech_chance = 15 на каждый шаг ИИ.</summary>
    [DataField]
    public float SpeechChance = 0.15f;

    [DataField]
    public TimeSpan SpeechInterval = TimeSpan.FromSeconds(5);

    [DataField]
    public EntProtoId Smoke = "ImperialTraitPoofSmoke";

    /// <summary>Реагенты, которыми корова доиться не должна (служебные).</summary>
    [DataField]
    public List<string> MilkBlacklist = new() { "Admin", "Debug" };

    [ViewVariables]
    public TimeSpan NextSpeech;
}

public sealed class ImperialWisdomCowRule : StationEventSystem<ImperialWisdomCowRuleComponent>
{
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;

    protected override void Started(EntityUid uid, ImperialWisdomCowRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);
        if (_places.RandomFreeTile() is not { } target)
            return;
        Spawn(comp.Cow, target);
        Spawn(comp.Smoke, target);
    }
}

public sealed class ImperialWisdomCowSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedCombatModeSystem _combat = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private readonly ImperialFishingSkillSystem _fishing = default!;

    private static readonly FieldInfo UdderReagent = typeof(UdderComponent).GetField(nameof(UdderComponent.ReagentId))!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialWisdomCowComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<ImperialWisdomCowComponent, InteractHandEvent>(OnInteractHand, before: new[] { typeof(Content.Shared.Interaction.InteractionPopupSystem) });
    }

    /// <summary>setup_udder: молоко — случайный реагент; немудрая корова зовётся иначе.</summary>
    private void OnMapInit(Entity<ImperialWisdomCowComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextSpeech = _timing.CurTime + ent.Comp.SpeechInterval;
        if (ent.Comp.Experience < 0)
            EntityManager.System<MetaDataSystem>().SetEntityName(ent, Loc.GetString("imperial-wisdom-cow-unwise"));

        if (!TryComp<UdderComponent>(ent, out var udder))
            return;
        var reagents = _proto.EnumeratePrototypes<ReagentPrototype>()
            .Where(r => !ent.Comp.MilkBlacklist.Any(b => r.ID.Contains(b)))
            .ToList();
        if (reagents.Count == 0)
            return;
        var milk = _random.Pick(reagents).ID;
        UdderReagent.SetValue(udder, new ProtoId<ReagentPrototype>(milk));
        Dirty(ent, udder);
        if (_solutions.TryGetSolution(ent.Owner, udder.SolutionName, out var soln, out var solution))
        {
            var volume = solution.Volume;
            _solutions.RemoveAllSolution(soln.Value);
            _solutions.TryAddReagent(soln.Value, new ReagentQuantity(milk, volume > 0 ? volume : FixedPoint2.New(30)), out _);
        }
    }

    /// <summary>attack_hand без боевого режима: шепчет мудрость, передаёт опыт и исчезает в дыму.</summary>
    private void OnInteractHand(Entity<ImperialWisdomCowComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || _mobState.IsDead(ent) || _combat.IsInCombatMode(args.User))
            return;
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("imperial-wisdom-cow-whisper", ("cow", ent.Owner)), args.User, args.User, PopupType.Medium);
        _fishing.AddExperience(args.User, ent.Comp.Experience);
        Spawn(ent.Comp.Smoke, Transform(ent).Coordinates);
        QueueDel(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ImperialWisdomCowComponent>();
        while (query.MoveNext(out var uid, out var cow))
        {
            if (now < cow.NextSpeech)
                continue;
            cow.NextSpeech = now + cow.SpeechInterval;
            if (_mobState.IsDead(uid) || !_random.Prob(cow.SpeechChance) || !_proto.TryIndex(cow.Wisdoms, out var wisdoms))
                continue;
            _chat.TrySendInGameICMessage(uid, Loc.GetString(_random.Pick(wisdoms.Values)), InGameICChatType.Speak, ChatTransmitRange.Normal);
        }
    }
}
