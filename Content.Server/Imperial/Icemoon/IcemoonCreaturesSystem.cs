using System.Linq;
using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server.Imperial.Lavaland.MegafaunaSleep;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.Damage.Systems;
using Content.Shared.Gibbing;
using Content.Shared.Imperial.ImperialVehicle.Components;
using Content.Shared.Imperial.Statues;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Pointing;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Content.Shared.Speech.Components;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.Icemoon;

/// <summary>component/tameable: волка можно приручить сырым мясом (15% и +5% за каждую неудачу).</summary>
[RegisterComponent]
public sealed partial class IcemoonTameableComponent : Component
{
    [DataField]
    public float TameChance = 15f;

    [DataField]
    public float BonusTameChance = 5f;

    [DataField]
    public ProtoId<TagPrototype> FoodTag = "Meat";

    [DataField]
    public EntProtoId Heart = "EffectHearts";

    /// <summary>Взрослые рапторы (кроме фиолетовых) кормом не приручаются; седло достаётся им при взрослении.</summary>
    [DataField]
    public bool TameByFeeding = true;
}

public enum IcemoonPetMode : byte
{
    Free,
    Follow,
    Stay,
    Attack,
}

/// <summary>Прирученный зверь: слушается хозяина (obeys_commands), на нём можно ездить (ridable).</summary>
[RegisterComponent]
public sealed partial class IcemoonTamedComponent : Component
{
    public EntityUid OwnerEntity;
    public IcemoonPetMode Mode = IcemoonPetMode.Follow;
    public EntityUid? AttackTarget;
    public TimeSpan AttackCommandUntil;
    public TimeSpan NextUpdate;

    [DataField]
    public TimeSpan UpdateDelay = TimeSpan.FromSeconds(1);

    [DataField]
    public TimeSpan AttackCommandDelay = TimeSpan.FromSeconds(10);
}

[RegisterComponent]
public sealed partial class IcemoonPetOwnerComponent : Component
{
    public HashSet<EntityUid> Pets = new();
}

/// <summary>ice_whelp: лепит статуи из ледяных глыб, ест мёртвых сородичей, обдаёт ели ледяным дыханием.</summary>
[RegisterComponent]
public sealed partial class IcemoonWhelpBehaviourComponent : Component
{
    [DataField]
    public float SearchRange = 9f;

    [DataField]
    public float CannibalRange = 10f;

    [DataField]
    public float HealOnCannibalize = 5f;

    [DataField]
    public Color StatueColor = Color.FromHex("#CFEFFF");

    public TimeSpan NextCheck;
    public TimeSpan NextSculpt;
    public TimeSpan NextTreeBurn;
    public EntityUid? Errand;
    public TimeSpan? ErrandDoneAt;

    [DataField]
    public TimeSpan ErrandDoneDelay = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan CheckDelay = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan SculptDelay = TimeSpan.FromMinutes(5);

    [DataField]
    public TimeSpan TreeBurnDelay = TimeSpan.FromMinutes(2);

    [DataField]
    public float UpdateWhelpRange = 1.6f;
}

/// <summary>mob/living/basic/tree: злая ель, удар может обездвижить (сильнее, если в руках пила или дрова).</summary>
[RegisterComponent]
public sealed partial class IcemoonTreeMobComponent : Component
{
    [DataField] public float ParalyzeChance = 0.15f;
    [DataField] public float AngerBoost = 0.5f;
    [DataField] public TimeSpan ParalyzeTime = TimeSpan.FromSeconds(5);
    [DataField] public List<string> InfuriatingTags = new() { "Wooden" };
}

/// <summary>/obj/structure/flora/rock/icy: глыба, из которой дракончики лепят статуи.</summary>
[RegisterComponent]
public sealed partial class IcemoonSculptableComponent : Component;

public sealed class IcemoonCreaturesSystem : EntitySystem
{
    private const string FollowKey = "ImperialPetFollowing";
    private const string StayKey = "ImperialPetStay";
    private const string AttackKey = "ImperialPetAttacking";
    private const string AttackCoordsKey = "ImperialPetTargetCoordinates";
    private const string ErrandKey = "ImperialWhelpErrand";
    private const string ErrandCoordsKey = "ImperialWhelpErrandCoordinates";

    private static readonly string[] StayCommands = { "sit", "stay", "stop", "сидеть", "лежать", "место", "фу", "стоп", "стой", "стоять" };
    private static readonly string[] FreeCommands = { "free", "loose", "гулять", "свобод" };
    private static readonly string[] FollowCommands = { "heel", "follow", "за мной", "к ноге", "ко мне", "рядом" };
    private static readonly string[] AttackCommands = { "attack", "sic", "kill", "фас", "атакуй", "взять", "убей" };

    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly NPCSystem _npc = default!;
    [Dependency] private readonly NpcFactionSystem _faction = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly GibbingSystem _gibbing = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly IcemoonMobsSystem _mobs = default!;
    [Dependency] private readonly MetaDataSystem _meta = default!;
    [Dependency] private readonly Content.Shared.Imperial.ImperialVehicle.SharedImperialVehicleSystem _vehicle = default!;
    [Dependency] private readonly Content.Shared.Hands.EntitySystems.SharedHandsSystem _hands = default!;
    [Dependency] private readonly Content.Shared.Stunnable.SharedStunSystem _stun = default!;
    [Dependency] private readonly Content.Shared.Buckle.SharedBuckleSystem _buckle = default!;

    private static readonly EntProtoId ImperialStatueCustom = "ImperialStatueCustom";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IcemoonTameableComponent, InteractUsingEvent>(OnFeed);
        SubscribeLocalEvent<IcemoonTamedComponent, ListenEvent>(OnListen);
        SubscribeLocalEvent<IcemoonTamedComponent, StrappedEvent>(OnRidden);
        SubscribeLocalEvent<IcemoonTamedComponent, UnstrappedEvent>(OnDismounted);
        SubscribeLocalEvent<IcemoonPetOwnerComponent, AfterPointedAtEvent>(OnOwnerPointed);
        SubscribeLocalEvent<IcemoonTreeMobComponent, Content.Shared.Weapons.Melee.Events.MeleeHitEvent>(OnTreeHit);
    }

    #region Приручение

    private void OnFeed(Entity<IcemoonTameableComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !ent.Comp.TameByFeeding || HasComp<IcemoonTamedComponent>(ent) || !_tag.HasTag(args.Used, ent.Comp.FoodTag) || !_mobState.IsAlive(ent))
            return;
        args.Handled = true;

        QueueDel(args.Used);
        _popup.PopupEntity(Loc.GetString("icemoon-tame-eats", ("mob", ent.Owner), ("food", args.Used)), ent);

        if (!_random.Prob(ent.Comp.TameChance / 100f))
        {
            ent.Comp.TameChance += ent.Comp.BonusTameChance;
            return;
        }

        Tame(ent, args.User);
    }

    /// <summary>tamed(): сердечки, хозяин в друзьях, послушание и седло.</summary>
    public void Tame(Entity<IcemoonTameableComponent> ent, EntityUid owner)
    {
        Spawn(ent.Comp.Heart, Transform(ent).Coordinates);
        _popup.PopupEntity(Loc.GetString("icemoon-tame-success", ("mob", ent.Owner)), ent, PopupType.Medium);

        var tamed = EnsureComp<IcemoonTamedComponent>(ent);
        tamed.OwnerEntity = owner;
        EnsureComp<IcemoonPetOwnerComponent>(owner).Pets.Add(ent);
        EnsureComp<ActiveListenerComponent>(ent);
        RemComp<LavalandMegafaunaSleepComponent>(ent);

        // Своего не трогает, чужих по-прежнему кусает.
        _faction.IgnoreEntity(ent.Owner, owner);

        if (TryComp<HTNComponent>(ent, out var htn))
        {
            htn.RootTask = new HTNCompoundTask { Task = "ImperialIcemoonTamedPetCompound" };
            _npc.WakeNPC(ent, htn);
        }

        // Седло описано в прототипе и выключено, пока зверь дикий.
        _buckle.StrapSetEnabled(ent, true);
        // Верхом зверь бежит со своей скоростью.
        var vehicle = EnsureComp<ImperialVehicleComponent>(ent);
        if (TryComp<Content.Shared.Movement.Components.MovementSpeedModifierComponent>(ent, out var speed))
        {
            _vehicle.SetSpeeds(ent, speed.BaseWalkSpeed, speed.BaseSprintSpeed, vehicle);
        }

        ApplyBlackboard((ent, tamed));
    }

    #endregion

    #region Команды

    private void OnListen(Entity<IcemoonTamedComponent> ent, ref ListenEvent args)
    {
        if (args.Source != ent.Comp.OwnerEntity || !_mobState.IsAlive(ent) || HasComp<ActorComponent>(ent))
            return;

        var text = args.Message.ToLowerInvariant();
        if (StayCommands.Any(text.Contains))
            ent.Comp.Mode = IcemoonPetMode.Stay;
        else if (FreeCommands.Any(text.Contains))
            ent.Comp.Mode = IcemoonPetMode.Free;
        else if (FollowCommands.Any(text.Contains))
            ent.Comp.Mode = IcemoonPetMode.Follow;
        else if (AttackCommands.Any(text.Contains))
        {
            ent.Comp.AttackCommandUntil = _timing.CurTime + ent.Comp.AttackCommandDelay;
            _popup.PopupEntity(Loc.GetString("icemoon-pet-await-target", ("mob", ent.Owner)), ent, ent.Comp.OwnerEntity);
            return;
        }
        else
            return;

        ent.Comp.AttackTarget = null;
        _chat.TrySendInGameICMessage(ent, Loc.GetString("icemoon-pet-obeys"), InGameICChatType.Emote, hideChat: false);
        ApplyBlackboard(ent);
    }

    /// <summary>pet_command/attack: хозяин указывает цель.</summary>
    private void OnOwnerPointed(Entity<IcemoonPetOwnerComponent> ent, ref AfterPointedAtEvent args)
    {
        foreach (var pet in ent.Comp.Pets.ToList())
        {
            if (!TryComp<IcemoonTamedComponent>(pet, out var tamed))
            {
                ent.Comp.Pets.Remove(pet);
                continue;
            }

            if (_timing.CurTime > tamed.AttackCommandUntil || args.Pointed == pet || args.Pointed == ent.Owner ||
                !HasComp<MobStateComponent>(args.Pointed))
                continue;

            tamed.AttackCommandUntil = TimeSpan.Zero;
            tamed.Mode = IcemoonPetMode.Attack;
            tamed.AttackTarget = args.Pointed;
            ApplyBlackboard((pet, tamed));
        }
    }

    private void ApplyBlackboard(Entity<IcemoonTamedComponent> ent)
    {
        var mode = ent.Comp.Mode;
        if (mode == IcemoonPetMode.Attack && (ent.Comp.AttackTarget is not { } t || TerminatingOrDeleted(t) || !_mobState.IsAlive(t)))
        {
            mode = ent.Comp.Mode = IcemoonPetMode.Follow;
            ent.Comp.AttackTarget = null;
        }

        if (mode == IcemoonPetMode.Attack && ent.Comp.AttackTarget is { } target)
        {
            _npc.SetBlackboard(ent, "Target", target);
            _npc.SetBlackboard(ent, AttackCoordsKey, _transform.GetMoverCoordinates(target));
        }

        if (mode == IcemoonPetMode.Follow && !TerminatingOrDeleted(ent.Comp.OwnerEntity))
            _npc.SetBlackboard(ent, "FollowTarget", _transform.GetMoverCoordinates(ent.Comp.OwnerEntity));

        _npc.SetBlackboard(ent, AttackKey, mode == IcemoonPetMode.Attack);
        _npc.SetBlackboard(ent, FollowKey, mode == IcemoonPetMode.Follow);
        _npc.SetBlackboard(ent, StayKey, mode == IcemoonPetMode.Stay);
    }

    /// <summary>Пока на волке едут, им правит всадник.</summary>
    private void OnRidden(Entity<IcemoonTamedComponent> ent, ref StrappedEvent args)
    {
        if (TryComp<HTNComponent>(ent, out var htn))
            _npc.SleepNPC(ent, htn);
    }

    private void OnDismounted(Entity<IcemoonTamedComponent> ent, ref UnstrappedEvent args)
    {
        if (_mobState.IsAlive(ent) && TryComp<HTNComponent>(ent, out var htn))
            _npc.WakeNPC(ent, htn);
    }

    #endregion

    private void OnTreeHit(Entity<IcemoonTreeMobComponent> ent, ref Content.Shared.Weapons.Melee.Events.MeleeHitEvent args)
    {
        if (!args.IsHit)
            return;
        foreach (var victim in args.HitEntities)
        {
            if (!HasComp<MobStateComponent>(victim))
                continue;
            var chance = ent.Comp.ParalyzeChance;
            foreach (var held in _hands.EnumerateHeld(victim))
            {
                if (ent.Comp.InfuriatingTags.Any(t => _tag.HasTag(held, t)))
                {
                    chance += ent.Comp.AngerBoost;
                    break;
                }
            }
            if (_random.Prob(chance))
                _stun.TryUpdateParalyzeDuration(victim, ent.Comp.ParalyzeTime);
        }
    }

    #region Дракончики

    private void UpdateWhelp(Entity<IcemoonWhelpBehaviourComponent> ent, TimeSpan now)
    {
        if (!_mobState.IsAlive(ent) || HasComp<LavalandMegafaunaSleepComponent>(ent))
            return;

        // Есть враг — не до статуй.
        if (_mobs.HasTarget(ent))
        {
            ClearErrand(ent);
            return;
        }

        if (ent.Comp.Errand is { } errand)
        {
            if (TerminatingOrDeleted(errand))
            {
                ClearErrand(ent);
                return;
            }

            if (!_transform.InRange(Transform(ent).Coordinates, Transform(errand).Coordinates, ent.Comp.UpdateWhelpRange))
            {
                ent.Comp.ErrandDoneAt = null;
                return;
            }

            if (ent.Comp.ErrandDoneAt == null)
            {
                ent.Comp.ErrandDoneAt = now + ent.Comp.ErrandDoneDelay;
                var msg = HasComp<IcemoonSculptableComponent>(errand) ? "icemoon-whelp-sculpting" : "icemoon-whelp-devouring";
                _popup.PopupEntity(Loc.GetString(msg, ("mob", ent.Owner)), ent, PopupType.Small);
                return;
            }

            if (now < ent.Comp.ErrandDoneAt)
                return;

            if (HasComp<IcemoonSculptableComponent>(errand))
                Sculpt(ent, errand);
            else if (_mobState.IsDead(errand))
            {
                _gibbing.Gib(errand);
                _damageable.HealEvenly(ent.Owner, ent.Comp.HealOnCannibalize);
            }

            ClearErrand(ent);
            return;
        }

        if (now < ent.Comp.NextCheck)
            return;
        ent.Comp.NextCheck = now + ent.Comp.CheckDelay;

        var coords = Transform(ent).Coordinates;

        // find_and_hunt_target/corpses/ice_whelp
        foreach (var other in _lookup.GetEntitiesInRange<IcemoonWhelpBehaviourComponent>(coords, ent.Comp.CannibalRange))
        {
            if (other.Owner == ent.Owner || !_mobState.IsDead(other) || (TryComp<Content.Shared.Movement.Pulling.Components.PullableComponent>(other, out var pullable) && pullable.BeingPulled))
                continue;
            SetErrand(ent, other);
            return;
        }

        // sculpt_statues: раз в 5 минут.
        if (now >= ent.Comp.NextSculpt)
        {
            foreach (var rock in _lookup.GetEntitiesInRange<IcemoonSculptableComponent>(coords, ent.Comp.SearchRange))
            {
                ent.Comp.NextSculpt = now + ent.Comp.SculptDelay;
                SetErrand(ent, rock);
                return;
            }
        }

        // burn_trees: раз в 2 минуты обдаёт ель ледяным дыханием.
        if (now >= ent.Comp.NextTreeBurn)
        {
            foreach (var tree in _lookup.GetEntitiesInRange(coords, ent.Comp.SearchRange, LookupFlags.Static))
            {
                if (MetaData(tree).EntityPrototype?.ID is not { } id || !id.StartsWith("FloraTree"))
                    continue;
                ent.Comp.NextTreeBurn = now + ent.Comp.TreeBurnDelay;
                _mobs.BreathAt(ent, tree);
                return;
            }
        }
    }

    /// <summary>create_sculpture: «пусть это послужит предупреждением».</summary>
    private void Sculpt(Entity<IcemoonWhelpBehaviourComponent> ent, EntityUid rock)
    {
        var statue = Spawn(ImperialStatueCustom, Transform(rock).Coordinates);
        var custom = EnsureComp<ImperialCustomStatueComponent>(statue);
        custom.Source = GetNetEntity(ent);
        custom.Model = MetaData(ent).EntityPrototype?.ID;
        custom.Color = ent.Comp.StatueColor;
        Dirty(statue, custom);
        _meta.SetEntityName(statue, Loc.GetString("icemoon-whelp-statue-name", ("mob", ent.Owner)));
        _meta.SetEntityDescription(statue, Loc.GetString("icemoon-whelp-statue-desc"));
        QueueDel(rock);
    }

    private void SetErrand(Entity<IcemoonWhelpBehaviourComponent> ent, EntityUid target)
    {
        ent.Comp.Errand = target;
        ent.Comp.ErrandDoneAt = null;
        _npc.SetBlackboard(ent, ErrandCoordsKey, new EntityCoordinates(target, Vector2.Zero));
        _npc.SetBlackboard(ent, ErrandKey, true);
    }

    private void ClearErrand(Entity<IcemoonWhelpBehaviourComponent> ent)
    {
        if (ent.Comp.Errand == null)
            return;
        ent.Comp.Errand = null;
        ent.Comp.ErrandDoneAt = null;
        _npc.SetBlackboard(ent, ErrandKey, false);
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var pets = EntityQueryEnumerator<IcemoonTamedComponent>();
        while (pets.MoveNext(out var uid, out var tamed))
        {
            if (now < tamed.NextUpdate)
                continue;
            tamed.NextUpdate = now + tamed.UpdateDelay;
            if (_mobState.IsAlive(uid))
                ApplyBlackboard((uid, tamed));
        }

        var whelps = EntityQueryEnumerator<IcemoonWhelpBehaviourComponent>();
        while (whelps.MoveNext(out var uid, out var whelp))
            UpdateWhelp((uid, whelp), now);
    }
}
