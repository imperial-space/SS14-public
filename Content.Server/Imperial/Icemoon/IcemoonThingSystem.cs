using System.Linq;
using Content.Server.Imperial.Lavaland.Megafauna;
using Content.Server.Imperial.Lavaland.MegafaunaSleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Drunk;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Imperial.Icemoon;
using Content.Shared.Imperial.Lavaland;
using Content.Shared.Interaction;
using Content.Shared.Jittering;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.Icemoon;

/// <summary>
/// mob/living/basic/boss/thing: Нечто из руины outpost31. Три фазы по 600 здоровья; исчерпав фазу, падает неуязвимым
/// на 10 секунд — за это время нужно перегрузить молекулярный ускоритель, иначе оно восстанавливает половину фазы.
/// </summary>
[RegisterComponent]
public sealed partial class IcemoonThingComponent : Component
{
    [DataField]
    public int Phase = 1;

    [DataField]
    public TimeSpan PhaseInvulTime = TimeSpan.FromSeconds(10f);

    /// <summary>BB_THETHING_NOAOE: до первой смены фазы только ближний бой.</summary>
    [DataField]
    public bool NoAoe = true;

    [DataField] public EntProtoId Spike = "ImperialThingSpike";
    [DataField] public EntProtoId Telegraph = "ImperialThingTelegraph";
    [DataField] public EntProtoId TelegraphBig = "ImperialThingTelegraphBig";
    [DataField] public EntProtoId AcidIncoming = "ImperialThingAcidIncoming";
    [DataField] public EntProtoId Dust = "ImperialThingDust";
    [DataField] public EntProtoId Decoy = "ImperialThingDecoy";
    [DataField] public EntProtoId Keycard = "ImperialThingLootKeycard";

    [DataField] public SoundSpecifier PhaseSound = new SoundPathSpecifier("/Audio/Imperial/blob/pop_expl.ogg");
    [DataField] public SoundSpecifier ShriekSound = new SoundPathSpecifier("/Audio/Imperial/Uplink/screech.ogg");
    [DataField] public SoundSpecifier ChargeHitSound = new SoundPathSpecifier("/Audio/Imperial/priest/null/rapierhit.ogg");
    [DataField] public SoundSpecifier RetreatSound = new SoundPathSpecifier("/Audio/Imperial/MartialArts/meteorimpact.ogg");
    [DataField] public SoundSpecifier GibSound = new SoundPathSpecifier("/Audio/Imperial/Icemoon/splort.ogg");

    public TimeSpan? InvulUntil;
    public bool AttackMode = true;
    public string? LastAoe;
    public TimeSpan NextThink;
    public TimeSpan NextAoe;
    public TimeSpan NextShriek;
    public TimeSpan NextCharge;
    public EntityCoordinates? SpawnCoords;
    public TimeSpan? ReturnAt;

    [DataField]
    public TimeSpan ThinkDelay = TimeSpan.FromSeconds(1);

    [DataField]
    public TimeSpan ReturnDelay = TimeSpan.FromMinutes(3);

    [DataField]
    public TimeSpan AoeDelay = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan AoeDelay2 = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan ShriekDelay = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan ShriekBoozePowerDelay = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan ShriekTime = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan ChargeDelay = TimeSpan.FromSeconds(1.5);

    [DataField]
    public TimeSpan ChargeStepTime = TimeSpan.FromSeconds(0.5);

    [DataField]
    public float ThinkChance = 0.6f;

    [DataField]
    public float ThinkSeconds = 1.6f;

    [DataField]
    public int DecimateRange = 2;

    [DataField]
    public float DecimateSeconds = 1.5f;

    [DataField]
    public float BigTendrilsSeconds = 2f;

    [DataField]
    public float CardinalTendrilsSeconds = 1.5f;

    [DataField]
    public int AcidSpitRange = 4;

    [DataField]
    public int ShriekRange = 2;

    [DataField]
    public float ShriekSeconds = 1.2f;

    [DataField]
    public float ShriekRange2 = 2.5f;

    [DataField]
    public float ChargeSeconds = 0.3f;

    [DataField]
    public float ChargeStepAmount = 35f;

    [DataField]
    public float ChargeStepRange = 0.5f;

    [DataField]
    public float ChargeStepStrength = 4f;

    [DataField]
    public float ChargeStepSeconds = 0.05f;
}

/// <summary>thing_boss_spike: лезвия из земли, 40 урона, пропускают только Нечто.</summary>
[RegisterComponent]
public sealed partial class IcemoonThingSpikeComponent : Component
{
    [DataField] public float Damage = 40f;
    [DataField] public float StructureDamage = 100f;
    [DataField] public float Expiry = 10f;
    [DataField] public SoundSpecifier HitSound = new SoundPathSpecifier("/Audio/Imperial/BloodCult/slice.ogg");
    [DataField] public SoundSpecifier MissSound = new SoundPathSpecifier("/Audio/Imperial/Icemoon/splort.ogg");
}

/// <summary>incoming_thing_acid: падающий плевок, через 0.85 с разливает кислоту 3×3.</summary>
[RegisterComponent]
public sealed partial class IcemoonThingAcidIncomingComponent : Component
{
    [DataField] public EntProtoId Acid = "ImperialThingAcid";
    [DataField] public TimeSpan Delay = TimeSpan.FromSeconds(0.85f);
    public TimeSpan? SplashAt;
}

/// <summary>thing_acid: лужа желудочной кислоты, 25 ожога на каждую ногу.</summary>
[RegisterComponent]
public sealed partial class IcemoonThingAcidComponent : Component
{
    [DataField] public float Damage = 50f;
    [DataField] public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Imperial/Icemoon/sizzle1.ogg");
}

/// <summary>thing_boss_phase_depleter: выдвигается из пола, пока Нечто неуязвимо.</summary>
[RegisterComponent]
public sealed partial class IcemoonThingDepleterComponent : Component
{
    [DataField] public SoundSpecifier OverloadSound = new SoundPathSpecifier("/Audio/Effects/explosion3.ogg");
    public bool Functional = true;
    public bool Raised;

    [DataField]
    public float DepleterDoAfterRange = 5f;

    [DataField]
    public float DepleterDoAfterStrength = 3f;
}

/// <summary>aggro_gate: световая стена арены, включается, пока у Нечто есть цель.</summary>
[RegisterComponent]
public sealed partial class IcemoonThingGateComponent : Component
{
    [DataField] public SoundSpecifier Sound = new SoundCollectionSpecifier("sparks");
}

public sealed class IcemoonThingSystem : EntitySystem
{
    private static readonly Color PhaseGlow = Color.FromHex("#A6FFA6");
    private static readonly Vector2i[] Cardinals = { new(0, 1), new(0, -1), new(1, 0), new(-1, 0) };

    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly MegafaunaAiSystem _ai = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly SharedDrunkSystem _drunk = default!;
    [Dependency] private readonly SharedJitteringSystem _jitter = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly StandingStateSystem _standing = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly Content.Shared.Mobs.Systems.MobStateSystem _mobState = default!;

    private static readonly EntProtoId ImperialThingDust = "ImperialThingDust";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IcemoonThingComponent, MapInitEvent>(OnThingInit);
        SubscribeLocalEvent<IcemoonThingComponent, DamageChangedEvent>(OnThingDamaged);
        SubscribeLocalEvent<IcemoonThingComponent, MobStateChangedEvent>(OnThingDeath);
        SubscribeLocalEvent<IcemoonThingComponent, MegafaunaTargetChangedEvent>(OnTargetChanged);

        SubscribeLocalEvent<IcemoonThingSpikeComponent, MapInitEvent>(OnSpikeInit);
        SubscribeLocalEvent<IcemoonThingSpikeComponent, PreventCollideEvent>(OnSpikeCollide);
        SubscribeLocalEvent<IcemoonThingAcidIncomingComponent, MapInitEvent>(OnIncomingInit);
        SubscribeLocalEvent<IcemoonThingAcidComponent, StartCollideEvent>(OnAcidCollide);

        SubscribeLocalEvent<IcemoonThingDepleterComponent, MapInitEvent>(OnDepleterInit);
        SubscribeLocalEvent<IcemoonThingDepleterComponent, ActivateInWorldEvent>(OnDepleterActivate);
        SubscribeLocalEvent<IcemoonThingDepleterComponent, IcemoonThingDepleterDoAfterEvent>(OnDepleterDoAfter);
        SubscribeLocalEvent<IcemoonThingGateComponent, MapInitEvent>(OnGateInit);
    }

    #region Фазы

    private void OnThingInit(Entity<IcemoonThingComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.SpawnCoords = Transform(ent).Coordinates;
        UpdateAppearance(ent);
    }

    /// <summary>adjust_health: урон сверх порога фазы срезается, а на пороге Нечто падает.</summary>
    private void OnThingDamaged(Entity<IcemoonThingComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || ent.Comp.InvulUntil != null || ent.Comp.Phase >= 3 || !_ai.IsAliveBoss(ent))
            return;

        var cap = _ai.GetMaxHealth(ent) / 3f * ent.Comp.Phase;
        var total = _damageable.GetTotalDamage((ent.Owner, args.Damageable)).Float();
        if (total < cap)
            return;

        if (total > cap)
            _ai.Heal(ent, total - cap);
        PhaseDepleted(ent);
    }

    /// <summary>phase_health_depleted: без машин (Нечто заспавнено вне руины) фаза сменяется сразу.</summary>
    private void PhaseDepleted(Entity<IcemoonThingComponent> ent)
    {
        if (ent.Comp.InvulUntil != null)
            return;

        var depleters = Depleters(ent).Where(d => d.Comp.Functional).ToList();
        if (depleters.Count == 0)
        {
            PhaseSucceeded(ent);
            return;
        }

        SetInvulnerable(ent, true);
        ent.Comp.InvulUntil = _timing.CurTime + ent.Comp.PhaseInvulTime;
        _appearance.SetData(ent, MegafaunaVisuals.Color, PhaseGlow);
        _popup.PopupEntity(Loc.GetString("icemoon-thing-staggered", ("boss", ent.Owner)), ent, PopupType.LargeCaution);
        foreach (var depleter in depleters)
            SetRaised(depleter, true);
    }

    /// <summary>phase_successfully_depleted: следующая фаза (после третьей — просто смерть).</summary>
    public void PhaseSucceeded(Entity<IcemoonThingComponent> ent)
    {
        _audio.PlayPvs(ent.Comp.PhaseSound, ent);
        ent.Comp.NoAoe = false;
        ent.Comp.InvulUntil = null;
        SetInvulnerable(ent, false);
        if (ent.Comp.Phase < 3)
        {
            ent.Comp.Phase++;
            _popup.PopupEntity(Loc.GetString("icemoon-thing-scream", ("boss", ent.Owner)), ent, PopupType.LargeCaution);
        }

        _appearance.SetData(ent, MegafaunaVisuals.Color, Color.White);
        UpdateAppearance(ent);
        foreach (var depleter in Depleters(ent))
            SetRaised(depleter, false);
        _audio.PlayPvs(ent.Comp.GibSound, ent);
    }

    /// <summary>phase_too_slow: Нечто приходит в себя и восстанавливает половину фазы.</summary>
    private void PhaseTooSlow(Entity<IcemoonThingComponent> ent)
    {
        ent.Comp.InvulUntil = null;
        SetInvulnerable(ent, false);
        _popup.PopupEntity(Loc.GetString("icemoon-thing-recovers", ("boss", ent.Owner)), ent, PopupType.LargeCaution);
        _ai.Heal(ent, _ai.GetMaxHealth(ent) / 3f * 0.5f);
        _appearance.SetData(ent, MegafaunaVisuals.Color, Color.White);
        foreach (var depleter in Depleters(ent))
            SetRaised(depleter, false);
    }

    private void SetInvulnerable(EntityUid uid, bool value)
    {
        if (TryComp<MegafaunaAiComponent>(uid, out var ai))
            ai.Invulnerable = value;
        _ai.SetImmobile(uid, value);
    }

    private void UpdateAppearance(Entity<IcemoonThingComponent> ent)
    {
        var state = _ai.IsAliveBoss(ent) ? $"p{ent.Comp.Phase}" : "dead";
        _appearance.SetData(ent, MegafaunaVisuals.State, state);
    }

    private void OnThingDeath(Entity<IcemoonThingComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        ent.Comp.InvulUntil = null;
        _appearance.SetData(ent, MegafaunaVisuals.Color, Color.White);
        UpdateAppearance(ent);
        Spawn(ent.Comp.Keycard, Transform(ent).Coordinates);
        SetGates(ent, false);
    }

    /// <summary>target_gained / target_lost: без цели 3 минуты — возвращается на место; ворота арены держатся, пока есть цель.</summary>
    private void OnTargetChanged(Entity<IcemoonThingComponent> ent, ref MegafaunaTargetChangedEvent args)
    {
        if (args.NewTarget != null)
        {
            ent.Comp.ReturnAt = null;
            SetGates(ent, true);
            return;
        }

        SetGates(ent, false);
        if (ent.Comp.SpawnCoords is { } spawn && (_transform.ToMapCoordinates(spawn).Position - _transform.GetMapCoordinates(ent).Position).Length() > 0.5f)
            ent.Comp.ReturnAt ??= _timing.CurTime + ent.Comp.ReturnDelay;
    }

    /// <summary>return_to_spawnloc: уходит сквозь землю туда, откуда пришло.</summary>
    private void ReturnToSpawn(Entity<IcemoonThingComponent> ent)
    {
        ent.Comp.ReturnAt = null;
        if (ent.Comp.SpawnCoords is not { } spawn || _ai.GetTarget(ent) != null)
            return;

        if (_ai.TryGetTile(ent, out var grid, out var tile))
        {
            foreach (var t in MegafaunaAiSystem.RangeTiles(tile, 1))
                _ai.SpawnAt(ent.Comp.Dust, grid, t);
        }

        _audio.PlayPvs(ent.Comp.RetreatSound, ent);
        _popup.PopupEntity(Loc.GetString("icemoon-thing-retreats", ("boss", ent.Owner)), ent, PopupType.Large);
        _transform.SetCoordinates(ent, spawn);
    }

    #endregion

    #region ИИ

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var things = EntityQueryEnumerator<IcemoonThingComponent, MegafaunaAiComponent>();
        while (things.MoveNext(out var uid, out var thing, out var ai))
        {
            var ent = (uid, thing);
            if (!_ai.IsAliveBoss(uid))
                continue;

            if (thing.InvulUntil is { } until && now >= until)
                PhaseTooSlow(ent);

            if (thing.ReturnAt is { } back && now >= back)
                ReturnToSpawn(ent);

            if (now < thing.NextThink || thing.InvulUntil != null || ai.Busy || HasComp<LavalandMegafaunaSleepComponent>(uid))
                continue;
            thing.NextThink = now + thing.ThinkDelay;

            if (ai.Target is { } target && !TerminatingOrDeleted(target))
                Think(ent, ai, target, now);
        }

        var incoming = EntityQueryEnumerator<IcemoonThingAcidIncomingComponent>();
        while (incoming.MoveNext(out var uid, out var acid))
        {
            if (acid.SplashAt is not { } at || now < at)
                continue;
            acid.SplashAt = null;
            if (!_ai.TryGetTile(uid, out var grid, out var tile))
                continue;
            foreach (var t in MegafaunaAiSystem.RangeTiles(tile, 1))
            {
                if (!_ai.IsBlocked(grid, t))
                    _ai.SpawnAt(acid.Acid, grid, t);
            }
        }
    }

    /// <summary>thing_boss_aoe / thing_boss_melee: по очереди площадная атака и ближний бой.</summary>
    private void Think(Entity<IcemoonThingComponent> ent, MegafaunaAiComponent ai, EntityUid target, TimeSpan now)
    {
        var dist = _ai.TileDistance(ent, target);

        if (!ent.Comp.NoAoe && !ent.Comp.AttackMode && _mobState.IsAlive(target))
        {
            ent.Comp.AttackMode = true;
            if (now >= ent.Comp.NextAoe)
            {
                var options = new List<string> { "decimate" };
                if (ent.Comp.Phase >= 2)
                {
                    options.Add("big_tendrils");
                    options.Add("cardinal_tendrils");
                }
                if (ent.Comp.Phase >= 3)
                    options.Add("acid_spit");
                options.Remove(ent.Comp.LastAoe ?? string.Empty);

                if (options.Count > 0)
                {
                    var pick = _random.Pick(options);
                    ent.Comp.LastAoe = pick;
                    UseAoe(ent, pick, target, now);

                    // prob(60): рывок вдогонку, если цель стоит на ногах.
                    if (_random.Prob(ent.Comp.ThinkChance) && !_standing.IsDown(target))
                        _ai.Schedule(ent, ent.Comp.ThinkSeconds, () => TryCharge(ent, target));
                    return;
                }
            }
        }

        ent.Comp.AttackMode = false;
        if (ent.Comp.Phase >= 2 && now >= ent.Comp.NextShriek && dist <= 2 && _mobState.IsAlive(target))
        {
            Shriek(ent);
            return;
        }

        if (dist >= 5)
            TryCharge(ent, target);
    }

    private void UseAoe(Entity<IcemoonThingComponent> ent, string ability, EntityUid target, TimeSpan now)
    {
        // MOB_SHARED_COOLDOWN_3: площадные атаки откатываются вместе.
        switch (ability)
        {
            case "decimate":
                ent.Comp.NextAoe = now + ent.Comp.AoeDelay;
                Decimate(ent);
                break;
            case "big_tendrils":
                ent.Comp.NextAoe = now + ent.Comp.AoeDelay2;
                BigTendrils(ent, target);
                break;
            case "cardinal_tendrils":
                ent.Comp.NextAoe = now + ent.Comp.AoeDelay;
                CardinalTendrils(ent);
                break;
            case "acid_spit":
                ent.Comp.NextAoe = now + ent.Comp.AoeDelay;
                AcidSpit(ent);
                break;
        }
    }

    #endregion

    #region Способности

    /// <summary>decimate: дрожит 1.5 с, затем лезвия вокруг в радиусе 2.</summary>
    private void Decimate(Entity<IcemoonThingComponent> ent)
    {
        if (!_ai.TryGetTile(ent, out var grid, out var center))
            return;

        _ai.SetImmobile(ent, true);
        _popup.PopupEntity(Loc.GetString("icemoon-thing-shakes", ("boss", ent.Owner)), ent, PopupType.MediumCaution);
        foreach (var t in MegafaunaAiSystem.RangeTiles(center, ent.Comp.DecimateRange))
        {
            if (t != center && !_ai.IsBlocked(grid, t))
                _ai.SpawnAt(ent.Comp.Telegraph, grid, t);
        }

        _ai.Schedule(ent, ent.Comp.DecimateSeconds, () =>
        {
            _ai.SetImmobile(ent, ent.Comp.InvulUntil != null);
            if (_ai.TryGetTile(ent, out var g, out var c))
                SpawnSpikes(ent, g, MegafaunaAiSystem.RangeTiles(c, ent.Comp.DecimateRange), false);
        });
    }

    /// <summary>big_tendrils: квадрат лезвий вокруг цели (радиус 2, когда у Нечто меньше трети здоровья).</summary>
    private void BigTendrils(Entity<IcemoonThingComponent> ent, EntityUid target)
    {
        if (!_ai.TryGetTile(target, out var grid, out var epicenter))
            return;

        _ai.SpawnAt(ent.Comp.TelegraphBig, grid, epicenter);
        _ai.Schedule(ent, ent.Comp.BigTendrilsSeconds, () =>
        {
            var radius = _ai.GetHealth(ent) <= _ai.GetMaxHealth(ent) / 3f ? 2 : 1;
            SpawnSpikes(ent, grid, MegafaunaAiSystem.RangeTiles(epicenter, radius), true);
        });
    }

    /// <summary>cardinal_tendrils: лезвия по четырём сторонам на 9 клеток, до первой стены.</summary>
    private void CardinalTendrils(Entity<IcemoonThingComponent> ent)
    {
        if (!_ai.TryGetTile(ent, out var grid, out var center))
            return;

        var tiles = new List<Vector2i>();
        foreach (var dir in Cardinals)
        {
            for (var i = 1; i <= 9; i++)
            {
                var t = center + dir * i;
                if (_ai.IsBlocked(grid, t))
                    break;
                tiles.Add(t);
            }
        }

        _ai.SetImmobile(ent, true);
        _popup.PopupEntity(Loc.GetString("icemoon-thing-shakes", ("boss", ent.Owner)), ent, PopupType.MediumCaution);
        foreach (var t in tiles)
            _ai.SpawnAt(ent.Comp.Telegraph, grid, t);

        _ai.Schedule(ent, ent.Comp.CardinalTendrilsSeconds, () =>
        {
            _ai.SetImmobile(ent, ent.Comp.InvulUntil != null);
            SpawnSpikes(ent, grid, tiles, true);
        });
    }

    /// <summary>acid_spit: 2–4 плевка кислотой на случайные клетки в радиусе 4.</summary>
    private void AcidSpit(Entity<IcemoonThingComponent> ent)
    {
        if (!_ai.TryGetTile(ent, out var grid, out var center))
            return;

        _popup.PopupEntity(Loc.GetString("icemoon-thing-spits", ("boss", ent.Owner)), ent, PopupType.MediumCaution);
        var tiles = MegafaunaAiSystem.RangeTiles(center, ent.Comp.AcidSpitRange).ToList();
        var count = _random.Next(2, 5);
        for (var i = 0; i < count; i++)
            _ai.SpawnAt(ent.Comp.AcidIncoming, grid, _random.Pick(tiles));
    }

    /// <summary>shriek: 1.2 с подготовки, затем замешательство, дрожь и выпадение предметов из рук в радиусе 2.</summary>
    private void Shriek(Entity<IcemoonThingComponent> ent)
    {
        if (!_ai.TryGetTile(ent, out var grid, out var center))
            return;

        ent.Comp.NextShriek = _timing.CurTime + ent.Comp.ShriekDelay;
        _ai.SetImmobile(ent, true);
        _popup.PopupEntity(Loc.GetString("icemoon-thing-holes", ("boss", ent.Owner)), ent, PopupType.MediumCaution);
        foreach (var t in MegafaunaAiSystem.RangeTiles(center, ent.Comp.ShriekRange))
            _ai.SpawnAt(ent.Comp.Telegraph, grid, t);

        _ai.Schedule(ent, ent.Comp.ShriekSeconds, () =>
        {
            _ai.SetImmobile(ent, ent.Comp.InvulUntil != null);
            _popup.PopupEntity(Loc.GetString("icemoon-thing-shrieks", ("boss", ent.Owner)), ent, PopupType.LargeCaution);
            _audio.PlayPvs(ent.Comp.ShriekSound, ent);
            foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(ent).Coordinates, ent.Comp.ShriekRange2))
            {
                if (mob.Owner == ent.Owner)
                    continue;
                _drunk.TryApplyDrunkenness(mob, ent.Comp.ShriekBoozePowerDelay);
                _jitter.DoJitter(mob, ent.Comp.ShriekTime, true);
                foreach (var held in _hands.EnumerateHeld(mob.Owner).ToList())
                    _hands.TryDrop(mob.Owner, held, checkActionBlocker: false);
            }
        });
    }

    /// <summary>charge/the_thing: рывок на 3 клетки за цель; в третьей фазе — два подряд.</summary>
    private void TryCharge(Entity<IcemoonThingComponent> ent, EntityUid target)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.NextCharge || ent.Comp.InvulUntil != null || !_ai.TryBeginAbility(ent))
            return;

        ent.Comp.NextCharge = now + ent.Comp.ChargeDelay;
        var count = ent.Comp.Phase == 3 ? 2 : 1;
        DoCharge(ent, target, count);
    }

    private void DoCharge(Entity<IcemoonThingComponent> ent, EntityUid target, int remaining)
    {
        if (remaining <= 0 || TerminatingOrDeleted(target) ||
            !_ai.TryGetTile(ent, out var grid, out var from) || !_ai.TryGetTile(target, out var targetGrid, out var targetTile) ||
            grid.Owner != targetGrid.Owner)
        {
            _ai.EndAbility(ent, 0f);
            return;
        }

        var end = targetTile + MegafaunaAiSystem.StepTowards(from, targetTile) * 3;
        _ai.SpawnAt(ent.Comp.Telegraph, grid, targetTile);
        Spawn(ent.Comp.Decoy, Transform(ent).Coordinates);

        _ai.Schedule(ent, ent.Comp.ChargeSeconds, () =>
        {
            if (!_ai.TryGetTile(ent, out _, out var start))
            {
                _ai.EndAbility(ent, 0f);
                return;
            }

            var steps = Math.Min(MegafaunaAiSystem.Chebyshev(start, end), 30);
            ChargeStep(ent, grid, end, steps, new HashSet<EntityUid> { ent.Owner }, () => DoCharge(ent, target, remaining - 1));
        });
    }

    private void ChargeStep(Entity<IcemoonThingComponent> ent, Entity<MapGridComponent> grid, Vector2i end, int remaining, HashSet<EntityUid> hit, Action onDone)
    {
        if (remaining <= 0 || !_ai.TryGetTile(ent, out _, out var current) || current == end)
        {
            onDone();
            return;
        }

        var next = current + MegafaunaAiSystem.StepTowards(current, end);
        if (_ai.IsBlocked(grid, next))
        {
            onDone();
            return;
        }

        foreach (var mob in _ai.MobsOnTile(grid, next))
        {
            if (!hit.Add(mob) || HasComp<MegafaunaAiComponent>(mob))
                continue;
            _popup.PopupEntity(Loc.GetString("icemoon-thing-lunges", ("boss", ent.Owner)), mob, mob, PopupType.LargeCaution);
            _ai.Damage(mob, "Slash", ent.Comp.ChargeStepAmount, ent);
            _stun.TryKnockdown(mob, ent.Comp.ChargeStepTime);
            _ai.PlaySound(ent.Comp.ChargeHitSound, Transform(mob).Coordinates);
            _ai.ShakeCamera(Transform(mob).Coordinates, ent.Comp.ChargeStepRange, ent.Comp.ChargeStepStrength);
        }

        _transform.SetCoordinates(ent, _ai.TileCenter(grid, next));
        _ai.Schedule(ent, ent.Comp.ChargeStepSeconds, () => ChargeStep(ent, grid, end, remaining - 1, hit, onDone));
    }

    private void SpawnSpikes(Entity<IcemoonThingComponent> ent, Entity<MapGridComponent> grid, IEnumerable<Vector2i> tiles, bool dust)
    {
        foreach (var t in tiles)
        {
            if (_ai.IsBlocked(grid, t) || HasSpike(grid, t))
                continue;
            if (dust)
                _ai.SpawnAt(ent.Comp.Dust, grid, t);
            _ai.SpawnAt(ent.Comp.Spike, grid, t);
        }
    }

    private bool HasSpike(Entity<MapGridComponent> grid, Vector2i tile)
    {
        foreach (var e in _lookup.GetLocalEntitiesIntersecting(grid, tile, 0f, LookupFlags.Static))
        {
            if (HasComp<IcemoonThingSpikeComponent>(e))
                return true;
        }
        return false;
    }

    #endregion

    #region Лезвия и кислота

    private void OnSpikeInit(Entity<IcemoonThingSpikeComponent> ent, ref MapInitEvent args)
    {
        var hitSomeone = false;
        if (_ai.TryGetTile(ent, out var grid, out var tile))
        {
            foreach (var e in _lookup.GetLocalEntitiesIntersecting(grid, tile, 0f).ToList())
            {
                if (e == ent.Owner || HasComp<MegafaunaAiComponent>(e) || HasComp<IcemoonThingSpikeComponent>(e))
                    continue;

                if (HasComp<MobStateComponent>(e))
                {
                    hitSomeone = true;
                    _ai.Damage(e, "Piercing", ent.Comp.Damage, ent);
                }
                else if (HasComp<DamageableComponent>(e) && TryComp<PhysicsComponent>(e, out var physics) && physics.Hard &&
                         (physics.CollisionLayer & (int) Content.Shared.Physics.CollisionGroup.Impassable) != 0)
                {
                    _ai.Damage(e, "Structural", ent.Comp.StructureDamage, ent);
                }
            }
        }

        _audio.PlayPvs(hitSomeone ? ent.Comp.HitSound : ent.Comp.MissSound, ent);
        var lifetime = hitSomeone ? ent.Comp.Expiry / 2f : ent.Comp.Expiry;
        _ai.Schedule(null, lifetime, () =>
        {
            if (!TerminatingOrDeleted(ent))
                QueueDel(ent);
        });
    }

    /// <summary>CanAllowThrough: сквозь лезвия проходит только само Нечто.</summary>
    private void OnSpikeCollide(Entity<IcemoonThingSpikeComponent> ent, ref PreventCollideEvent args)
    {
        if (HasComp<IcemoonThingComponent>(args.OtherEntity))
            args.Cancelled = true;
    }

    private void OnIncomingInit(Entity<IcemoonThingAcidIncomingComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.SplashAt = _timing.CurTime + ent.Comp.Delay;
    }

    private void OnAcidCollide(Entity<IcemoonThingAcidComponent> ent, ref StartCollideEvent args)
    {
        var victim = args.OtherEntity;
        if (!HasComp<MobStateComponent>(victim) || HasComp<MegafaunaAiComponent>(victim) || TerminatingOrDeleted(ent))
            return;

        _ai.Damage(victim, "Caustic", ent.Comp.Damage, ent);
        _popup.PopupEntity(Loc.GetString("icemoon-thing-acid-burn"), victim, victim, PopupType.LargeCaution);
        _audio.PlayPvs(ent.Comp.Sound, victim);
        QueueDel(ent);
    }

    #endregion

    #region Ускорители и ворота

    private IEnumerable<Entity<IcemoonThingDepleterComponent>> Depleters(EntityUid thing)
    {
        var grid = Transform(thing).GridUid;
        var query = EntityQueryEnumerator<IcemoonThingDepleterComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var depleter, out var xform))
        {
            if (xform.GridUid == grid)
                yield return (uid, depleter);
        }
    }

    private Entity<IcemoonThingComponent>? ThingOnGrid(EntityUid uid)
    {
        var grid = Transform(uid).GridUid;
        var query = EntityQueryEnumerator<IcemoonThingComponent, TransformComponent>();
        while (query.MoveNext(out var thing, out var comp, out var xform))
        {
            if (xform.GridUid == grid)
                return (thing, comp);
        }
        return null;
    }

    private void OnDepleterInit(Entity<IcemoonThingDepleterComponent> ent, ref MapInitEvent args)
    {
        SetRaised(ent, false, true);
    }

    /// <summary>go_in_floor / go_out_floor.</summary>
    private void SetRaised(Entity<IcemoonThingDepleterComponent> ent, bool raised, bool force = false)
    {
        if (!ent.Comp.Functional && raised)
            return;
        if (ent.Comp.Raised == raised && !force)
            return;

        ent.Comp.Raised = raised;
        if (TryComp<PhysicsComponent>(ent, out var physics))
            _physics.SetCanCollide(ent, raised, body: physics);

        var state = ent.Comp.Functional ? (raised ? "thingdepleter" : "thingdepleter_infloor") : "thingdepleter_broken";
        _appearance.SetData(ent, MegafaunaVisuals.State, state);
        if (raised && _ai.TryGetTile(ent, out var grid, out var tile))
            _ai.SpawnAt(ImperialThingDust, grid, tile);
    }

    private void OnDepleterActivate(Entity<IcemoonThingDepleterComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !ent.Comp.Functional || !ent.Comp.Raised || ThingOnGrid(ent) == null)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("icemoon-thing-depleter-overloading"), ent, PopupType.Medium);
        _appearance.SetData(ent, MegafaunaVisuals.State, "thingdepleter_overriding");
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, 1f, new IcemoonThingDepleterDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnDepleterDoAfter(Entity<IcemoonThingDepleterComponent> ent, ref IcemoonThingDepleterDoAfterEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (args.Cancelled)
        {
            if (ent.Comp.Raised)
                _appearance.SetData(ent, MegafaunaVisuals.State, "thingdepleter");
            return;
        }

        if (!ent.Comp.Functional || !ent.Comp.Raised || ThingOnGrid(ent) is not { } thing)
            return;

        _audio.PlayPvs(ent.Comp.OverloadSound, ent);
        _ai.ShakeCamera(Transform(ent).Coordinates, ent.Comp.DepleterDoAfterRange, ent.Comp.DepleterDoAfterStrength);
        ent.Comp.Functional = false;
        PhaseSucceeded(thing);
        SetRaised(ent, false, true);
    }

    private void OnGateInit(Entity<IcemoonThingGateComponent> ent, ref MapInitEvent args)
    {
        SetGate(ent, false, false);
    }

    private void SetGates(EntityUid thing, bool closed)
    {
        var grid = Transform(thing).GridUid;
        var query = EntityQueryEnumerator<IcemoonThingGateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var gate, out var xform))
        {
            if (xform.GridUid == grid)
                SetGate((uid, gate), closed, true);
        }
    }

    /// <summary>bar_the_gates / open_gates: стена из света видна и непроходима, только пока идёт бой.</summary>
    private void SetGate(Entity<IcemoonThingGateComponent> ent, bool closed, bool sound)
    {
        if (TryComp<PhysicsComponent>(ent, out var physics))
            _physics.SetCanCollide(ent, closed, body: physics);
        _appearance.SetData(ent, MegafaunaVisuals.Color, closed ? Color.White : Color.Transparent);
        if (sound)
            _audio.PlayPvs(ent.Comp.Sound, ent);
    }

    #endregion
}
