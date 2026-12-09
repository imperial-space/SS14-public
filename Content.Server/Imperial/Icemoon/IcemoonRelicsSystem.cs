using System.Linq;
using Content.Server.Chemistry.Containers.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Imperial.Fugitives;
using Content.Server.Imperial.Languages;
using Content.Server.Polymorph.Systems;
using Content.Server.Shuttles.Systems;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Gibbing;
using Content.Shared.Hands;
using Content.Shared.Imperial.Icemoon;
using Content.Shared.Imperial.Languages;
using Content.Shared.Imperial.Lavaland;
using Content.Shared.Imperial.Vision;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Jittering;
using Content.Shared.Kitchen.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Temperature.Components;
using Content.Shared.Verbs;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Content.Shared.Damage.Prototypes;
using Content.Shared.NPC.Prototypes;

namespace Content.Server.Imperial.Icemoon;

public enum IcemoonMonsterCoreKind : byte
{
    /// <summary>regenerative_core/legion: полное исцеление.</summary>
    Regenerative,
    /// <summary>rush_gland: 30 секунд ускорения.</summary>
    Rush,
}

/// <summary>organ/monster_core: через 4 минуты портится, если не стабилизировать сывороткой.</summary>
[RegisterComponent]
public sealed partial class IcemoonMonsterCoreComponent : Component
{
    [DataField]
    public IcemoonMonsterCoreKind Kind;

    [DataField]
    public TimeSpan DecayTime = TimeSpan.FromMinutes(4);

    [DataField(required: true)]
    public string BaseState = string.Empty;

    public TimeSpan DecayAt;
    public bool Preserved;
    public bool Inert;

    [DataField]
    public TimeSpan ApplyCoreRushDelay = TimeSpan.FromSeconds(30);
}

/// <summary>mining_stabilizer: сыворотка, останавливающая порчу ядра.</summary>
[RegisterComponent]
public sealed partial class IcemoonCoreStabilizerComponent : Component;

/// <summary>status_effect/lobster_rush: ускорение после железы лобстросити.</summary>
[RegisterComponent]
public sealed partial class IcemoonLobsterRushComponent : Component
{
    public TimeSpan Until;
}

/// <summary>/obj/item/greentext: кто выберется с ним на ЦК — тот и победил.</summary>
[RegisterComponent]
public sealed partial class IcemoonGreentextComponent : Component
{
    public EntityUid? Holder;
    public HashSet<EntityUid> Touched = new();
}

/// <summary>/obj/item/wisp_lantern: выпускает дружелюбный огонёк, который светит над головой.</summary>
[RegisterComponent]
public sealed partial class IcemoonWispLanternComponent : Component
{
    [DataField]
    public EntProtoId Wisp = "ImperialIcemoonWisp";

    public EntityUid? Released;
    public EntityUid? OwnerEntity;
}

/// <summary>gloves/butchering: разделка голыми руками, быстро.</summary>
[RegisterComponent]
public sealed partial class IcemoonButcheringGlovesComponent : Component
{
    [DataField]
    public float DelayModifier = 0.25f;

    public EntityUid? Wearer;
}

/// <summary>/obj/structure/necropolis_gate: каменные врата, открываются рукой.</summary>
[RegisterComponent]
public sealed partial class IcemoonNecropolisGateComponent : Component
{
    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/stonedoor_openclose.ogg");

    [DataField]
    public bool Locked;

    public bool Open;
    public TimeSpan NextToggle;

    [DataField]
    public TimeSpan ToggleDelay = TimeSpan.FromSeconds(2);
}

/// <summary>hot_spring/cursed: окунувшийся превращается в случайное существо или человека другой расы.</summary>
[RegisterComponent]
public sealed partial class IcemoonCursedSpringComponent : Component
{
    [DataField]
    public List<EntProtoId> Animals = new();

    [DataField]
    public List<EntProtoId> Humanoids = new();

    [DataField]
    public float SpringStepChance = 0.5f;
}

/// <summary>TRAIT_HOT_SPRING_CURSED: разум уже окунался.</summary>
[RegisterComponent]
public sealed partial class IcemoonSpringCursedComponent : Component;

/// <summary>/obj/item/book_of_babel: учит всем языкам и рассыпается.</summary>
[RegisterComponent]
public sealed partial class IcemoonBabelBookComponent : Component;

/// <summary>/obj/structure/healingfountain: 20 ед. крови бога раз в 3 минуты.</summary>
[RegisterComponent]
public sealed partial class IcemoonHealingFountainComponent : Component
{
    [DataField]
    public string Reagent = "BloodOfGod";

    [DataField]
    public float Amount = 20f;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(3);

    public TimeSpan ReadyAt;
}

/// <summary>/obj/structure/sacrificealtar: пристёгнутого можно принести в жертву (альт-действие).</summary>
[RegisterComponent]
public sealed partial class IcemoonSacrificeAltarComponent : Component;

/// <summary>overloader_trap: невидимая ловушка у машины, бьёт током всех рядом (кроме Синдиката).</summary>
[RegisterComponent]
public sealed partial class IcemoonOverloaderTrapComponent : Component
{
    [DataField] public float TriggerRange = 1.5f;
    [DataField] public float ShockDamage = 35f;
    [DataField] public TimeSpan StunTime = TimeSpan.FromSeconds(1.5);
    [DataField] public TimeSpan TriggerDelay = TimeSpan.FromSeconds(0.7);
    [DataField] public TimeSpan Cooldown = TimeSpan.FromSeconds(4);
    [DataField] public int Uses = 4;
    [DataField] public SoundSpecifier Sound = new SoundCollectionSpecifier("sparks");

    public TimeSpan NextTrigger;
    public TimeSpan? ShockAt;

    [DataField]
    public TimeSpan UpdateTrapTime = TimeSpan.FromSeconds(5);
}

/// <summary>lava/plasma: холодная жидкая плазма — 15 токсинов и 25 ожога в секунду, её можно зачерпнуть.</summary>
[RegisterComponent]
public sealed partial class IcemoonPlasmaRiverComponent : Component
{
    [DataField] public float Toxin = 15f;
    [DataField] public float Burn = 25f;
    [DataField] public float Temperature = 100f;
    [DataField] public string Reagent = "Plasma";
    [DataField] public float ScoopAmount = 10f;
}

/// <summary>Кто сейчас стоит в плазме.</summary>
[RegisterComponent]
public sealed partial class IcemoonInPlasmaComponent : Component
{
    public HashSet<EntityUid> Sources = new();
    public TimeSpan NextTick;

    [DataField]
    public TimeSpan TickDelay = TimeSpan.FromSeconds(1);
}

/// <summary>Лунка во льду (fishing_spot ice_fishing).</summary>
[RegisterComponent]
public sealed partial class IcemoonIceHoleComponent : Component;

/// <summary>death_drops: что выпадает из моба при смерти (ядро легиона, тело заражённого).</summary>
[RegisterComponent]
public sealed partial class IcemoonDeathDropsComponent : Component
{
    [DataField]
    public List<EntProtoId> Drops = new();
}

public sealed class IcemoonRelicsSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly MovementSpeedModifierSystem _speed = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly PolymorphSystem _polymorph = default!;
    [Dependency] private readonly ImperialFugitivesRuleSystem _fugitives = default!;
    [Dependency] private readonly ImperialLanguageSystem _languages = default!;
    [Dependency] private readonly SolutionContainerSystem _solutions = default!;
    [Dependency] private readonly GibbingSystem _gibbing = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly SharedJitteringSystem _jitter = default!;
    [Dependency] private readonly EmergencyShuttleSystem _emergency = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;
    [Dependency] private readonly Content.Shared.DoAfter.SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly Robust.Server.GameObjects.MapSystem _map = default!;
    [Dependency] private readonly Robust.Shared.Map.ITileDefinitionManager _tileDefs = default!;

    private readonly Dictionary<EntityUid, Robust.Shared.Map.EntityCoordinates> _pendingHoles = new();
    [Dependency] private readonly Content.Server.Temperature.Systems.TemperatureSystem _temperature = default!;

    private static readonly ProtoId<DamageTypePrototype> PoisonDamageType = "Poison";
    private static readonly ProtoId<DamageTypePrototype> ColdDamageType = "Cold";
    private static readonly ProtoId<DamageTypePrototype> ShockDamageType = "Shock";

    private static readonly EntProtoId ImperialIceFishingHole = "ImperialIceFishingHole";
    private static readonly ProtoId<NpcFactionPrototype> SyndicateNpcFaction = "Syndicate";

    private const float IceHoleDugRange = 0.3f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IcemoonMonsterCoreComponent, MapInitEvent>(OnCoreInit);
        SubscribeLocalEvent<IcemoonMonsterCoreComponent, UseInHandEvent>(OnCoreUse);
        SubscribeLocalEvent<IcemoonMonsterCoreComponent, AfterInteractEvent>(OnCoreApply);
        SubscribeLocalEvent<IcemoonMonsterCoreComponent, ExaminedEvent>(OnCoreExamined);
        SubscribeLocalEvent<IcemoonCoreStabilizerComponent, AfterInteractEvent>(OnStabilize);
        SubscribeLocalEvent<IcemoonLobsterRushComponent, RefreshMovementSpeedModifiersEvent>(OnRushSpeed);

        SubscribeLocalEvent<IcemoonGreentextComponent, GotEquippedHandEvent>(OnGreentextPicked);
        SubscribeLocalEvent<IcemoonGreentextComponent, GotUnequippedHandEvent>(OnGreentextDropped);
        SubscribeLocalEvent<RoundEndTextAppendEvent>(OnRoundEnd);

        SubscribeLocalEvent<IcemoonWispLanternComponent, UseInHandEvent>(OnLanternUse);
        SubscribeLocalEvent<IcemoonWispLanternComponent, ComponentShutdown>(OnLanternShutdown);

        SubscribeLocalEvent<IcemoonButcheringGlovesComponent, GotEquippedEvent>(OnGlovesEquipped);
        SubscribeLocalEvent<IcemoonButcheringGlovesComponent, GotUnequippedEvent>(OnGlovesUnequipped);

        SubscribeLocalEvent<IcemoonNecropolisGateComponent, MapInitEvent>(OnGateInit);
        SubscribeLocalEvent<IcemoonNecropolisGateComponent, ActivateInWorldEvent>(OnGateActivate);

        SubscribeLocalEvent<IcemoonCursedSpringComponent, StepTriggeredOnEvent>(OnSpringStep);
        SubscribeLocalEvent<IcemoonCursedSpringComponent, StepTriggerAttemptEvent>(OnStepAttempt);
        SubscribeLocalEvent<IcemoonBabelBookComponent, UseInHandEvent>(OnBabelUse);
        SubscribeLocalEvent<IcemoonHealingFountainComponent, ActivateInWorldEvent>(OnFountainUse);
        SubscribeLocalEvent<IcemoonSacrificeAltarComponent, GetVerbsEvent<AlternativeVerb>>(OnAltarVerbs);

        SubscribeLocalEvent<IcemoonPlasmaRiverComponent, StepTriggeredOnEvent>(OnPlasmaStep);
        SubscribeLocalEvent<IcemoonPlasmaRiverComponent, StepTriggeredOffEvent>(OnPlasmaLeave);
        SubscribeLocalEvent<IcemoonPlasmaRiverComponent, StepTriggerAttemptEvent>(OnPlasmaAttempt);
        SubscribeLocalEvent<IcemoonPlasmaRiverComponent, InteractUsingEvent>(OnPlasmaScoop);

        SubscribeLocalEvent<IcemoonDeathDropsComponent, MobStateChangedEvent>(OnDropsDeath);
        SubscribeLocalEvent<Content.Shared.Burial.Components.ShovelComponent, AfterInteractEvent>(OnShovelIce);
        SubscribeLocalEvent<Content.Shared.Burial.Components.ShovelComponent, IcemoonIceHoleDoAfterEvent>(OnIceHoleDug);
    }

    #region Ядра монстров

    private void OnCoreInit(Entity<IcemoonMonsterCoreComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.DecayAt = _timing.CurTime + ent.Comp.DecayTime;
        _appearance.SetData(ent, MegafaunaVisuals.State, ent.Comp.BaseState);
    }

    private void OnCoreUse(Entity<IcemoonMonsterCoreComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        ApplyCore(ent, args.User, args.User);
    }

    private void OnCoreApply(Entity<IcemoonMonsterCoreComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<MobStateComponent>(target))
            return;
        args.Handled = true;
        ApplyCore(ent, target, args.User);
    }

    /// <summary>apply_to: ядро расходуется.</summary>
    private void ApplyCore(Entity<IcemoonMonsterCoreComponent> ent, EntityUid target, EntityUid user)
    {
        if (ent.Comp.Inert)
        {
            _popup.PopupEntity(Loc.GetString("icemoon-core-inert", ("core", ent.Owner)), user, user);
            return;
        }

        if (_mobState.IsDead(target))
        {
            _popup.PopupEntity(Loc.GetString("icemoon-core-dead", ("target", target)), user, user);
            return;
        }

        switch (ent.Comp.Kind)
        {
            case IcemoonMonsterCoreKind.Regenerative:
                // status_effect/regenerative_core: fully_heal(HEAL_CC_STATUS).
                _damageable.ClearAllDamage(target);
                _stun.TryUnstun(target);
                _popup.PopupEntity(Loc.GetString("icemoon-core-regen", ("target", target)), target, PopupType.Medium);
                break;
            case IcemoonMonsterCoreKind.Rush:
                EnsureComp<IcemoonLobsterRushComponent>(target).Until = _timing.CurTime + ent.Comp.ApplyCoreRushDelay;
                _speed.RefreshMovementSpeedModifiers(target);
                _popup.PopupEntity(Loc.GetString("icemoon-core-rush", ("target", target)), target, PopupType.Medium);
                break;
        }

        QueueDel(ent);
    }

    private void OnCoreExamined(Entity<IcemoonMonsterCoreComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Inert)
        {
            args.PushMarkup(Loc.GetString("icemoon-core-examine-inert"));
            return;
        }
        if (ent.Comp.Preserved)
        {
            args.PushMarkup(Loc.GetString("icemoon-core-examine-preserved"));
            return;
        }

        var minutes = (int) Math.Ceiling((ent.Comp.DecayAt - _timing.CurTime).TotalMinutes);
        args.PushMarkup(Loc.GetString("icemoon-core-examine-fresh", ("minutes", Math.Max(minutes, 0))));
    }

    private void OnStabilize(Entity<IcemoonCoreStabilizerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || !TryComp<IcemoonMonsterCoreComponent>(args.Target, out var core))
            return;
        args.Handled = true;

        if (core.Inert)
        {
            _popup.PopupEntity(Loc.GetString("icemoon-core-stabilize-failed"), args.User, args.User);
            return;
        }

        core.Preserved = true;
        _appearance.SetData(args.Target.Value, MegafaunaVisuals.State, core.BaseState + "_stable");
        _popup.PopupEntity(Loc.GetString("icemoon-core-stabilized"), args.User, args.User);
        QueueDel(ent);
    }

    private void OnRushSpeed(Entity<IcemoonLobsterRushComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        args.ModifySpeed(1.5f, 1.5f);
    }

    #endregion

    #region Гринтекст

    private void OnGreentextPicked(Entity<IcemoonGreentextComponent> ent, ref GotEquippedHandEvent args)
    {
        ent.Comp.Holder = args.User;
        ent.Comp.Touched.Add(args.User);
        _popup.PopupEntity(Loc.GetString("icemoon-greentext-pickup"), args.User, args.User, PopupType.Large);
    }

    private void OnGreentextDropped(Entity<IcemoonGreentextComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (ent.Comp.Holder == args.User)
            ent.Comp.Holder = null;
        _popup.PopupEntity(Loc.GetString("icemoon-greentext-drop"), args.User, args.User, PopupType.LargeCaution);
    }

    /// <summary>check_winner: держатель на ЦК к концу раунда — победитель.</summary>
    private void OnRoundEnd(RoundEndTextAppendEvent ev)
    {
        var query = EntityQueryEnumerator<IcemoonGreentextComponent>();
        while (query.MoveNext(out _, out var text))
        {
            if (text.Holder is not { } holder || TerminatingOrDeleted(holder) || !_mobState.IsAlive(holder))
                continue;
            if (!_emergency.IsTargetEscaping(holder) && !_emergency.GetCentcommMaps().Contains(Transform(holder).MapUid ?? EntityUid.Invalid))
                continue;

            ev.AddLine(Loc.GetString("icemoon-greentext-winner", ("name", Name(holder))));
        }
    }

    #endregion

    #region Фонарь, перчатки, врата

    private void OnLanternUse(Entity<IcemoonWispLanternComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (ent.Comp.Released is { } wisp)
        {
            QueueDel(wisp);
            ent.Comp.Released = null;
            if (ent.Comp.OwnerEntity is { } owner)
                RemComp<ImperialNightVisionComponent>(owner);
            ent.Comp.OwnerEntity = null;
            _appearance.SetData(ent, MegafaunaVisuals.State, "lantern-blue-on");
            _popup.PopupEntity(Loc.GetString("icemoon-wisp-return"), args.User, args.User);
            return;
        }

        // orbit(user): огонёк кружит над головой и светит, глаза видят в темноте.
        var spawned = Spawn(ent.Comp.Wisp, Transform(args.User).Coordinates);
        _transform.SetParent(spawned, args.User);
        _transform.SetLocalPosition(spawned, new System.Numerics.Vector2(0f, 0.6f));
        ent.Comp.Released = spawned;
        ent.Comp.OwnerEntity = args.User;
        EnsureComp<ImperialNightVisionComponent>(args.User);
        _appearance.SetData(ent, MegafaunaVisuals.State, "lantern-blue");
        _popup.PopupEntity(Loc.GetString("icemoon-wisp-release"), args.User, args.User);
    }

    private void OnLanternShutdown(Entity<IcemoonWispLanternComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Released is { } wisp)
            QueueDel(wisp);
        if (ent.Comp.OwnerEntity is { } owner && !TerminatingOrDeleted(owner))
            RemComp<ImperialNightVisionComponent>(owner);
    }

    private void OnGlovesEquipped(Entity<IcemoonButcheringGlovesComponent> ent, ref GotEquippedEvent args)
    {
        if ((args.SlotFlags & SlotFlags.GLOVES) == 0 || HasComp<SharpComponent>(args.EquipTarget))
            return;
        var sharp = AddComp<SharpComponent>(args.EquipTarget);
        sharp.ButcherDelayModifier = ent.Comp.DelayModifier;
        Dirty(args.EquipTarget, sharp);
        ent.Comp.Wearer = args.EquipTarget;
    }

    private void OnGlovesUnequipped(Entity<IcemoonButcheringGlovesComponent> ent, ref GotUnequippedEvent args)
    {
        if (ent.Comp.Wearer != args.EquipTarget)
            return;
        RemComp<SharpComponent>(args.EquipTarget);
        ent.Comp.Wearer = null;
    }

    private void OnGateInit(Entity<IcemoonNecropolisGateComponent> ent, ref MapInitEvent args)
    {
        _appearance.SetData(ent, MegafaunaVisuals.Overlay, "door");
    }

    private void OnGateActivate(Entity<IcemoonNecropolisGateComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || _timing.CurTime < ent.Comp.NextToggle)
            return;
        args.Handled = true;

        if (ent.Comp.Locked)
        {
            _popup.PopupEntity(Loc.GetString("icemoon-gate-locked"), ent, args.User);
            return;
        }

        ent.Comp.NextToggle = _timing.CurTime + ent.Comp.ToggleDelay;
        ent.Comp.Open = !ent.Comp.Open;
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _appearance.SetData(ent, MegafaunaVisuals.Overlay, ent.Comp.Open ? string.Empty : "door");
        if (TryComp<PhysicsComponent>(ent, out var physics))
            _physics.SetCanCollide(ent, !ent.Comp.Open, body: physics);
    }

    #endregion

    #region Источник, книга, фонтан, алтарь

    private void OnStepAttempt(Entity<IcemoonCursedSpringComponent> ent, ref StepTriggerAttemptEvent args)
    {
        args.Continue = true;
    }

    /// <summary>dip_in: wabbajack(человек или животное), потом на безопасную клетку станции.</summary>
    private void OnSpringStep(Entity<IcemoonCursedSpringComponent> ent, ref StepTriggeredOnEvent args)
    {
        var victim = args.Tripper;
        if (!_mobState.IsAlive(victim) || !_mind.TryGetMind(victim, out var mindId, out _) || HasComp<IcemoonSpringCursedComponent>(mindId))
            return;

        var pool = _random.Prob(ent.Comp.SpringStepChance) ? ent.Comp.Animals : ent.Comp.Humanoids;
        if (pool.Count == 0)
            return;

        EnsureComp<IcemoonSpringCursedComponent>(mindId);
        var config = new PolymorphConfiguration
        {
            Entity = _random.Pick(pool),
            Forced = true,
            Inventory = PolymorphInventoryChange.Drop,
            TransferName = true,
            RevertOnCrit = false,
            RevertOnDeath = false,
        };

        if (_polymorph.PolymorphEntity(victim, config) is not { } transformed)
            return;

        if (_fugitives.FindMaintenanceSpawn() is { } safe)
            _transform.SetCoordinates(transformed, safe);
        _popup.PopupEntity(Loc.GetString("icemoon-spring-transformed"), transformed, transformed, PopupType.Large);
    }

    private void OnBabelUse(Entity<IcemoonBabelBookComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        foreach (var language in _proto.EnumeratePrototypes<ImperialLanguagePrototype>())
        {
            _languages.SetBlocked(args.User, language.ID, false);
            _languages.GrantLanguage(args.User, language.ID);
        }

        _popup.PopupEntity(Loc.GetString("icemoon-babel-read"), args.User, args.User, PopupType.Medium);
        QueueDel(ent);
    }

    private void OnFountainUse(Entity<IcemoonHealingFountainComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (_timing.CurTime < ent.Comp.ReadyAt)
        {
            _popup.PopupEntity(Loc.GetString("icemoon-fountain-empty"), ent, args.User);
            return;
        }

        if (!_solutions.TryGetInjectableSolution(args.User, out var solution, out _) &&
            !_solutions.TryGetSolution(args.User, "chemicals", out solution, out _))
            return;

        _solutions.TryAddReagent(solution.Value, ent.Comp.Reagent, ent.Comp.Amount, out _);
        ent.Comp.ReadyAt = _timing.CurTime + ent.Comp.Cooldown;
        _appearance.SetData(ent, MegafaunaVisuals.State, "fountain");
        _popup.PopupEntity(Loc.GetString("icemoon-fountain-used"), ent, args.User);
    }

    private void OnAltarVerbs(Entity<IcemoonSacrificeAltarComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !TryComp<StrapComponent>(ent, out var strap) || strap.BuckledEntities.Count == 0)
            return;

        var victim = strap.BuckledEntities.First();
        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("icemoon-altar-sacrifice"),
            Act = () =>
            {
                _popup.PopupEntity(Loc.GetString("icemoon-altar-sacrificed", ("victim", victim)), user, user, PopupType.LargeCaution);
                _gibbing.Gib(victim, user: user);
            },
        });
    }

    #endregion

    #region Плазма

    private void OnPlasmaAttempt(Entity<IcemoonPlasmaRiverComponent> ent, ref StepTriggerAttemptEvent args)
    {
        args.Continue = HasComp<MobStateComponent>(args.Tripper);
    }

    private void OnPlasmaStep(Entity<IcemoonPlasmaRiverComponent> ent, ref StepTriggeredOnEvent args)
    {
        EnsureComp<IcemoonInPlasmaComponent>(args.Tripper).Sources.Add(ent);
    }

    private void OnPlasmaLeave(Entity<IcemoonPlasmaRiverComponent> ent, ref StepTriggeredOffEvent args)
    {
        if (!TryComp<IcemoonInPlasmaComponent>(args.Tripper, out var inPlasma))
            return;
        inPlasma.Sources.Remove(ent);
        if (inPlasma.Sources.Count == 0)
            RemComp<IcemoonInPlasmaComponent>(args.Tripper);
    }

    /// <summary>reagent_scoopable_atom: ёмкостью можно зачерпнуть плазму.</summary>
    private void OnPlasmaScoop(Entity<IcemoonPlasmaRiverComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_solutions.TryGetRefillableSolution(args.Used, out var solution, out _))
            return;
        args.Handled = true;
        _solutions.TryAddReagent(solution.Value, ent.Comp.Reagent, ent.Comp.ScoopAmount, out _);
        _popup.PopupEntity(Loc.GetString("icemoon-plasma-scoop"), args.User, args.User);
    }

    #endregion

    /// <summary>ice/dig_hole: лопатой во льду прорубается лунка для подлёдной рыбалки.</summary>
    private void OnShovelIce(Entity<Content.Shared.Burial.Components.ShovelComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target != null || !args.CanReach || !IceTileAt(args.ClickLocation, out _))
            return;
        args.Handled = true;
        _doAfter.TryStartDoAfter(new Content.Shared.DoAfter.DoAfterArgs(EntityManager, args.User, 5f, new IcemoonIceHoleDoAfterEvent(), ent, used: ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
        _pendingHoles[args.User] = args.ClickLocation;
    }

    private void OnIceHoleDug(Entity<Content.Shared.Burial.Components.ShovelComponent> ent, ref IcemoonIceHoleDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !_pendingHoles.Remove(args.User, out var coords) || !IceTileAt(coords, out var center))
            return;
        args.Handled = true;
        foreach (var e in _lookup.GetEntitiesInRange(center, IceHoleDugRange))
        {
            if (HasComp<IcemoonIceHoleComponent>(e))
                return;
        }
        Spawn(ImperialIceFishingHole, center);
        _popup.PopupEntity(Loc.GetString("icemoon-ice-hole-dug"), args.User, args.User);
    }

    private bool IceTileAt(Robust.Shared.Map.EntityCoordinates coords, out Robust.Shared.Map.EntityCoordinates center)
    {
        center = coords;
        if (_transform.GetGrid(coords) is not { } grid || !TryComp<Robust.Shared.Map.Components.MapGridComponent>(grid, out var gridComp))
            return false;
        if (!_map.TryGetTileRef(grid, gridComp, coords, out var tile) || _tileDefs[tile.Tile.TypeId].ID != "FloorIce")
            return false;
        center = _map.GridTileToLocal(grid, gridComp, tile.GridIndices);
        return true;
    }

    private void OnDropsDeath(Entity<IcemoonDeathDropsComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;
        foreach (var drop in ent.Comp.Drops)
            Spawn(drop, Transform(ent).Coordinates);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var cores = EntityQueryEnumerator<IcemoonMonsterCoreComponent>();
        while (cores.MoveNext(out var uid, out var core))
        {
            if (core.Inert || core.Preserved || now < core.DecayAt)
                continue;
            core.Inert = true;
            _appearance.SetData(uid, MegafaunaVisuals.State, core.BaseState + "_decayed");
        }

        var rushes = EntityQueryEnumerator<IcemoonLobsterRushComponent>();
        while (rushes.MoveNext(out var uid, out var rush))
        {
            if (now < rush.Until)
                continue;
            RemComp<IcemoonLobsterRushComponent>(uid);
            _speed.RefreshMovementSpeedModifiers(uid);
        }

        var fountains = EntityQueryEnumerator<IcemoonHealingFountainComponent>();
        while (fountains.MoveNext(out var uid, out var fountain))
        {
            if (fountain.ReadyAt != TimeSpan.Zero && now >= fountain.ReadyAt)
            {
                fountain.ReadyAt = TimeSpan.Zero;
                _appearance.SetData(uid, MegafaunaVisuals.State, "fountain-red");
            }
        }

        var bathers = EntityQueryEnumerator<IcemoonInPlasmaComponent>();
        while (bathers.MoveNext(out var uid, out var bath))
        {
            if (now < bath.NextTick)
                continue;
            bath.NextTick = now + bath.TickDelay;
            if (!bath.Sources.Any(s => TryComp<IcemoonPlasmaRiverComponent>(s, out _)) || !_mobState.IsAlive(uid))
                continue;

            var river = Comp<IcemoonPlasmaRiverComponent>(bath.Sources.First(s => HasComp<IcemoonPlasmaRiverComponent>(s)));
            var damage = new DamageSpecifier();
            damage.DamageDict[PoisonDamageType] = river.Toxin;
            damage.DamageDict[ColdDamageType] = river.Burn;
            _damageable.TryChangeDamage(uid, damage);

            if (TryComp<TemperatureComponent>(uid, out var temp) && temp.CurrentTemperature > river.Temperature)
                _temperature.ForceChangeTemperature(uid, MathF.Max(river.Temperature, temp.CurrentTemperature - 20f), temp);
        }

        var traps = EntityQueryEnumerator<IcemoonOverloaderTrapComponent>();
        while (traps.MoveNext(out var uid, out var trap))
            UpdateTrap((uid, trap), now);
    }

    /// <summary>HasProximity → trigger: пауза 0.7 с, затем удар током по всем рядом.</summary>
    private void UpdateTrap(Entity<IcemoonOverloaderTrapComponent> ent, TimeSpan now)
    {
        if (ent.Comp.ShockAt is { } at)
        {
            if (now < at)
                return;
            ent.Comp.ShockAt = null;
            _audio.PlayPvs(ent.Comp.Sound, ent);
            foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(ent).Coordinates, ent.Comp.TriggerRange))
            {
                if (IsSyndicate(mob))
                    continue;
                var shock = new DamageSpecifier();
                shock.DamageDict[ShockDamageType] = ent.Comp.ShockDamage;
                _damageable.TryChangeDamage(mob.Owner, shock);
                _stun.TryUpdateParalyzeDuration(mob.Owner, ent.Comp.StunTime);
                _jitter.DoJitter(mob, ent.Comp.UpdateTrapTime, true);
            }

            if (--ent.Comp.Uses <= 0)
                QueueDel(ent);
            return;
        }

        if (now < ent.Comp.NextTrigger)
            return;

        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(ent).Coordinates, ent.Comp.TriggerRange))
        {
            if (!_mobState.IsAlive(mob) || IsSyndicate(mob))
                continue;
            ent.Comp.NextTrigger = now + ent.Comp.Cooldown;
            ent.Comp.ShockAt = now + ent.Comp.TriggerDelay;
            return;
        }
    }

    private bool IsSyndicate(EntityUid uid)
    {
        return TryComp<NpcFactionMemberComponent>(uid, out var faction) && faction.Factions.Any(f => f == SyndicateNpcFaction);
    }
}
