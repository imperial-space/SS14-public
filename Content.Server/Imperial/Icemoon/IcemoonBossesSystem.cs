using System.Linq;
using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server.Imperial.Lavaland.Megafauna;
using Content.Server.Polymorph.Components;
using Content.Server.Polymorph.Systems;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Imperial.Lavaland;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Imperial.Icemoon;

/// <summary>megafauna/wendigo: удары о землю, телепорт, ударные волны по кругу, спиралью и волной.</summary>
[RegisterComponent]
public sealed partial class IcemoonWendigoComponent : Component
{
    [DataField] public EntProtoId Shockwave = "ImperialWendigoShockwave";
    [DataField] public EntProtoId SpiralShockwave = "ImperialWendigoShockwaveSpiral";
    [DataField] public EntProtoId WaveShockwave = "ImperialWendigoShockwaveWave";
    [DataField] public float BaseSpeed = 1.6f;
    [DataField] public SoundSpecifier ScreamSound = new SoundPathSpecifier("/Audio/Imperial/Icemoon/demon_dies.ogg");
    [DataField] public SoundSpecifier SlamSound = new SoundPathSpecifier("/Audio/Imperial/Icemoon/bamf.ogg");

    /// <summary>starting: точка появления, куда он прыгает перед ударными волнами.</summary>
    [ViewVariables] public EntityCoordinates? Start;
    [ViewVariables] public TimeSpan NextScream;
    [ViewVariables] public Vector2i? LastTile;
    [ViewVariables] public bool Enraged;

    [DataField]
    public TimeSpan ScreamDelay = TimeSpan.FromSeconds(10);

    [DataField]
    public int WendigoOpenFireRange = 5;

    [DataField]
    public float WendigoOpenFireCooldown = 10f;

    [DataField]
    public float WendigoOpenFireSeconds = 0.3f;

    [DataField]
    public float WendigoOpenFireCooldown2 = 3f;

    [DataField]
    public float WendigoOpenFireSeconds2 = 0.5f;

    [DataField]
    public float WendigoOpenFireChance = 0.5f;

    [DataField]
    public float ScreamRange = 7f;

    [DataField]
    public float ScreamStrength = 6f;

    [DataField]
    public float SlamBaseThrowSpeed = 8f;

    [DataField]
    public float SlamAmount = 20f;

    [DataField]
    public float AlternatingCircleSeconds = 3f;

    [DataField]
    public float SpiralShotsSeconds = 3f;

    [DataField]
    public float SpiralShotsSeconds2 = 0.1f;

    [DataField]
    public float WaveShotsSeconds = 3f;

    [DataField]
    public float WaveShotsSeconds2 = 0.6f;
}

/// <summary>megafauna/demonic_frost_miner: морозные сферы со шрапнелью, снежный пулемёт, ледяной дробовик.</summary>
[RegisterComponent]
public sealed partial class IcemoonFrostMinerComponent : Component
{
    [DataField] public EntProtoId FrostOrb = "ImperialFrostMinerOrb";
    [DataField] public EntProtoId IceBlast = "ImperialFrostMinerIceBlast";
    [DataField] public EntProtoId Snowball = "ImperialFrostMinerSnowball";
    [DataField] public List<EntProtoId> Loot = new();
    /// <summary>loot: всегда — кристалл ледяной энергии.</summary>
    [DataField] public List<EntProtoId> GuaranteedLoot = new();

    [ViewVariables] public bool Enraged;
    [ViewVariables] public bool Enraging;

    [DataField]
    public TimeSpan BurstDelay = TimeSpan.FromSeconds(2);

    [DataField]
    public float MinerOpenFireCooldown = 6f;

    [DataField]
    public float MinerOpenFireCooldown2 = 1.5f;

    [DataField]
    public float MinerOpenFireCooldown3 = 4f;

    [DataField]
    public float EnrageSeconds = 6f;

    [DataField]
    public float EnrageRange = 9f;

    [DataField]
    public float EnrageStrength = 6f;

    [DataField]
    public float FrostOrbsSpeed = 4f;

    [DataField]
    public float MachineGunSeconds = 0.1f;

    [DataField]
    public float IceShotgunSeconds = 0.8f;

    [DataField]
    public float MinerMeleeAmount = 50f;

    [DataField]
    public float MinerMeleeBaseThrowSpeed = 8f;
}

/// <summary>Снаряд, летящий по дуге (wendigo_shockwave: угол меняется по мере полёта).</summary>
[RegisterComponent]
public sealed partial class IcemoonCurvingProjectileComponent : Component
{
    /// <summary>Градусов поворота в секунду.</summary>
    [DataField] public float TurnRate;
}

/// <summary>frost_orb: наводится на цель и через 2 секунды разлетается шрапнелью.</summary>
[RegisterComponent]
public sealed partial class IcemoonHomingProjectileComponent : Component
{
    [ViewVariables] public EntityUid? Target;
    [ViewVariables] public EntityUid? Shooter;
    [ViewVariables] public TimeSpan? BurstAt;
    [DataField] public float TurnRate = 120f;
    [DataField] public EntProtoId? Shrapnel;
}

/// <summary>/obj/item/wendigo_blood: выпить — обращаться в белого медведя.</summary>
[RegisterComponent]
public sealed partial class IcemoonWendigoBloodComponent : Component
{
    [DataField] public ProtoId<PolymorphPrototype> Polymorph = "ImperialWendigoPolarBear";
}

public sealed class IcemoonBossesSystem : EntitySystem
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly Robust.Shared.Timing.IGameTiming _timing = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly MegafaunaAiSystem _ai = default!;
    [Dependency] private readonly IcemoonLootSystem _loot = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly PolymorphSystem _polymorph = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly ThrowingSystem _throwing = default!;

    private const float ShockwaveSpeed = 10f;

    private static readonly EntProtoId EffectSparks = "EffectSparks";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IcemoonWendigoComponent, MapInitEvent>(OnWendigoMapInit);
        SubscribeLocalEvent<IcemoonWendigoComponent, MegafaunaOpenFireEvent>(OnWendigoOpenFire);
        SubscribeLocalEvent<IcemoonWendigoComponent, Content.Shared.Movement.Systems.RefreshMovementSpeedModifiersEvent>(OnWendigoSpeed);
        SubscribeLocalEvent<IcemoonFrostMinerComponent, MegafaunaOpenFireEvent>(OnMinerOpenFire);
        SubscribeLocalEvent<IcemoonFrostMinerComponent, MeleeHitEvent>(OnMinerMelee);
        SubscribeLocalEvent<IcemoonFrostMinerComponent, MobStateChangedEvent>(OnMinerDeath);
        SubscribeLocalEvent<IcemoonWendigoBloodComponent, UseInHandEvent>(OnBloodUse);
    }

    private void Say(EntityUid uid, string message)
    {
        _chat.TrySendInGameICMessage(uid, message, InGameICChatType.Speak, ChatTransmitRange.Normal, hideLog: true, ignoreActionBlocker: true);
    }

    #region Вендиго

    private void OnWendigoMapInit(Entity<IcemoonWendigoComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Start = Transform(ent).Coordinates;
    }

    private void OnWendigoSpeed(Entity<IcemoonWendigoComponent> ent, ref Content.Shared.Movement.Systems.RefreshMovementSpeedModifiersEvent args)
    {
        // WENDIGO_ENRAGED: speed 6 → 4.
        if (ent.Comp.Enraged)
            args.ModifySpeed(1.5f, 1.5f);
    }

    /// <summary>OpenFire(): удар о землю, телепорт (в ярости — с дробовиком) или крик и ударные волны.</summary>
    private void OnWendigoOpenFire(Entity<IcemoonWendigoComponent> ent, ref MegafaunaOpenFireEvent args)
    {
        var target = args.Target;
        var enraged = _ai.GetHealth(ent) <= _ai.GetMaxHealth(ent) * 0.5f;
        if (enraged != ent.Comp.Enraged)
        {
            ent.Comp.Enraged = enraged;
            EntityManager.System<Content.Shared.Movement.Systems.MovementSpeedModifierSystem>().RefreshMovementSpeedModifiers(ent);
        }

        if (!_ai.TryBeginAbility(ent))
            return;

        var screamReady = _timing.CurTime >= ent.Comp.NextScream;
        var attack = _random.Next(1, screamReady ? 4 : 3);
        switch (attack)
        {
            case 1:
                Slam(ent, ent.Comp.WendigoOpenFireRange, 8, () => _ai.EndAbility(ent, ent.Comp.WendigoOpenFireCooldown));
                break;
            case 2:
                Teleport(ent, target);
                if (enraged)
                    _ai.Schedule(ent, ent.Comp.WendigoOpenFireSeconds, () => Shotgun(ent, target));
                _ai.EndAbility(ent, ent.Comp.WendigoOpenFireCooldown);
                break;
            default:
                ent.Comp.NextScream = _timing.CurTime + ent.Comp.ScreamDelay;
                if (ent.Comp.Start is { } start)
                    _transform.SetCoordinates(ent, start);
                Scream(ent);
                var wave = _random.Next(1, enraged ? 4 : 3);
                _ai.SetImmobile(ent, true);
                Action done = () =>
                {
                    _ai.SetImmobile(ent, false);
                    _ai.EndAbility(ent, ent.Comp.WendigoOpenFireCooldown2);
                };
                _ai.Schedule(ent, ent.Comp.WendigoOpenFireSeconds2, () =>
                {
                    switch (wave)
                    {
                        case 1: AlternatingCircle(ent, enraged, 8, done); break;
                        case 2: SpiralShots(ent, target, enraged, 40, 1, done); break;
                        default: WaveShots(ent, 12, _random.Prob(ent.Comp.WendigoOpenFireChance) ? 1 : -1, done); break;
                    }
                });
                break;
        }
    }

    /// <summary>wendigo_scream(): рёв, тряска экрана у всех рядом.</summary>
    private void Scream(Entity<IcemoonWendigoComponent> ent)
    {
        var coords = Transform(ent).Coordinates;
        Say(ent, "GwaHOOOOOOOOOOOOOOOOOOOOO");
        _ai.PlaySound(ent.Comp.ScreamSound, coords, 10f);
        _ai.ShakeCamera(coords, ent.Comp.ScreamRange, ent.Comp.ScreamStrength);
    }

    /// <summary>wendigo_slam(): ударная волна расходится кольцами, отбрасывает и ранит.</summary>
    private void Slam(Entity<IcemoonWendigoComponent> ent, int range, float throwRange, Action? done)
    {
        var center = _transform.GetMapCoordinates(ent);
        var hit = new HashSet<EntityUid>();
        for (var r = 0; r <= range; r++)
        {
            var radius = r;
            _ai.Schedule(ent, 0.15f * r, () =>
            {
                _ai.PlaySound(ent.Comp.SlamSound, Transform(ent).Coordinates, 2f);
                foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(center, radius + 0.5f))
                {
                    if (mob.Owner == ent.Owner || !hit.Add(mob))
                        continue;
                    var dir = _transform.GetMapCoordinates(mob).Position - center.Position;
                    if (dir.LengthSquared() < 0.01f)
                        dir = new Vector2(0, 1);
                    _throwing.TryThrow(mob, dir.Normalized() * throwRange, ent.Comp.SlamBaseThrowSpeed, ent, doSpin: true);
                    _ai.Damage(mob, "Blunt", ent.Comp.SlamAmount, ent);
                    _popup.PopupEntity(Loc.GetString("imperial-wendigo-slam"), mob, mob, PopupType.LargeCaution);
                }
                if (radius == range)
                    done?.Invoke();
            });
        }
    }

    /// <summary>teleport: на границу круга радиусом 6 вокруг цели.</summary>
    private void Teleport(Entity<IcemoonWendigoComponent> ent, EntityUid target)
    {
        var center = _transform.GetMapCoordinates(target);
        var offset = new Angle(_random.NextFloat() * MathF.Tau).ToVec() * 6f;
        Spawn(EffectSparks, Transform(ent).Coordinates);
        _transform.SetMapCoordinates(ent, new MapCoordinates(center.Position + offset, center.MapId));
    }

    /// <summary>shotgun_blast/wendigo: 5 волн веером ±20°.</summary>
    private void Shotgun(Entity<IcemoonWendigoComponent> ent, EntityUid target)
    {
        if (TerminatingOrDeleted(target))
            return;
        var angle = _ai.ByondAngle(Transform(ent).Coordinates, Transform(target).Coordinates);
        foreach (var spread in new[] { -20f, -10f, 0f, 10f, 20f })
            _ai.ShootProjectile(ent, ent.Comp.Shockwave, angle + spread, ShockwaveSpeed * 0.5f);
    }

    /// <summary>alternating_circle: 8 колец по 24 волны со смещением на полшага.</summary>
    private void AlternatingCircle(Entity<IcemoonWendigoComponent> ent, bool enraged, int remaining, Action done)
    {
        if (remaining <= 0)
        {
            _ai.Schedule(ent, ent.Comp.AlternatingCircleSeconds, done);
            return;
        }
        var offset = remaining % 2;
        for (var shot = 1; shot <= 24; shot++)
            _ai.ShootProjectile(ent, ent.Comp.Shockwave, shot * 15f + offset * 7.5f, ShockwaveSpeed * (enraged ? 1f : 0.66f));
        _ai.Schedule(ent, enraged ? 0.4f : 0.6f, () => AlternatingCircle(ent, enraged, remaining - 1, done));
    }

    /// <summary>spiral_shots/wendigo: 40 тиков спирали, по 5 (в ярости 2) волн за тик.</summary>
    private void SpiralShots(Entity<IcemoonWendigoComponent> ent, EntityUid target, bool enraged, int remaining, int shot, Action done)
    {
        if (remaining <= 0 || TerminatingOrDeleted(target))
        {
            _ai.Schedule(ent, ent.Comp.SpiralShotsSeconds, done);
            return;
        }
        var toTarget = _ai.ByondAngle(Transform(ent).Coordinates, Transform(target).Coordinates);
        var perTick = enraged ? 2 : 5;
        var change = (5f + (enraged ? shot / 6f : 0f));
        for (var count = 1; count <= perTick; count++)
            _ai.ShootProjectile(ent, ent.Comp.SpiralShockwave, toTarget + shot * change + count * 360f / perTick, ShockwaveSpeed);
        _ai.Schedule(ent, ent.Comp.SpiralShotsSeconds2, () => SpiralShots(ent, target, enraged, remaining - 1, shot + 1, done));
    }

    /// <summary>wave: 12 залпов по 6 волн, летящих по дуге.</summary>
    private void WaveShots(Entity<IcemoonWendigoComponent> ent, int remaining, int direction, Action done)
    {
        if (remaining <= 0)
        {
            _ai.Schedule(ent, ent.Comp.WaveShotsSeconds, done);
            return;
        }
        var shootTimes = 13 - remaining;
        for (var shot = 1; shot <= 6; shot++)
        {
            var bolt = _ai.ShootProjectile(ent, ent.Comp.WaveShockwave, shot * 60f + shootTimes * 5f * direction * -1, ShockwaveSpeed * 0.25f);
            if (TryComp<IcemoonCurvingProjectileComponent>(bolt, out var curve))
                curve.TurnRate *= direction;
        }
        _ai.Schedule(ent, ent.Comp.WaveShotsSeconds2, () => WaveShots(ent, remaining - 1, direction, done));
    }

    #endregion

    #region Демонический морозный шахтёр

    /// <summary>OpenFire(): лёгкая или тяжёлая версия одной из трёх атак (в ярости тяжёлые чаще).</summary>
    private void OnMinerOpenFire(Entity<IcemoonFrostMinerComponent> ent, ref MegafaunaOpenFireEvent args)
    {
        if (ent.Comp.Enraging)
            return;

        // FROST_MINER_SHOULD_ENRAGE: на 25% — полное лечение и вторая фаза.
        if (!ent.Comp.Enraged && _ai.GetHealth(ent) <= _ai.GetMaxHealth(ent) * 0.25f)
        {
            Enrage(ent);
            return;
        }

        if (!_ai.TryBeginAbility(ent))
            return;

        var target = args.Target;
        var easy = _random.Prob(ent.Comp.Enraged ? 0.4f : 0.8f);
        var speed = ShockwaveSpeed * (ent.Comp.Enraged ? 2f : 1f);
        switch (_random.Next(1, 4))
        {
            case 1:
                FrostOrbs(ent, target, easy ? 8 : 16, easy ? 1f : 0.5f, () => _ai.EndAbility(ent, ent.Comp.MinerOpenFireCooldown));
                break;
            case 2:
                if (easy)
                    MachineGun(ent, target, 60, 45f, speed * 0.66f, () => _ai.EndAbility(ent, ent.Comp.MinerOpenFireCooldown2));
                else
                    MachineGun(ent, target, 40, 5f, speed * 0.66f, () =>
                    {
                        for (var i = 0; i < 32; i++)
                            _ai.ShootProjectile(ent, ent.Comp.Snowball, _random.NextFloat(0f, 360f), speed * 0.66f);
                        _ai.EndAbility(ent, ent.Comp.MinerOpenFireCooldown2);
                    });
                break;
            default:
                var patterns = easy
                    ? new[] { new[] { -40f, -20f, 0f, 20f, 40f }, new[] { -30f, -10f, 10f, 30f } }
                    : new[] { Enumerable.Range(0, 12).Select(i => i * 30f).ToArray(), new[] { -30f, -15f, 0f, 15f, 30f } };
                IceShotgun(ent, target, patterns, 5, speed * 0.66f, () => _ai.EndAbility(ent, ent.Comp.MinerOpenFireCooldown3));
                break;
        }
    }

    /// <summary>check_enraged(): взлетает, лечится, на 6 секунд замирает и падает во второй фазе.</summary>
    private void Enrage(Entity<IcemoonFrostMinerComponent> ent)
    {
        ent.Comp.Enraged = true;
        ent.Comp.Enraging = true;
        _ai.Heal(ent, _ai.GetMaxHealth(ent));
        _ai.SetImmobile(ent, true);
        Say(ent, Loc.GetString("imperial-frost-miner-enrage"));
        _ai.Schedule(ent, ent.Comp.EnrageSeconds, () =>
        {
            _appearance.SetData(ent, MegafaunaVisuals.State, "demonic_miner_phase2");
            _ai.PlaySound(new SoundPathSpecifier("/Audio/Effects/explosion3.ogg"), Transform(ent).Coordinates, 5f);
            _ai.ShakeCamera(Transform(ent).Coordinates, ent.Comp.EnrageRange, ent.Comp.EnrageStrength);
            _ai.Heal(ent, _ai.GetMaxHealth(ent));
            _ai.SetImmobile(ent, false);
            ent.Comp.Enraging = false;
        });
    }

    /// <summary>rapid_fire/shrapnel: морозные сферы наводятся на цель и через 2 с разлетаются шестью ледяными зарядами.</summary>
    private void FrostOrbs(Entity<IcemoonFrostMinerComponent> ent, EntityUid target, int remaining, float delay, Action done)
    {
        if (remaining <= 0 || TerminatingOrDeleted(target))
        {
            done();
            return;
        }
        var angle = _ai.ByondAngle(Transform(ent).Coordinates, Transform(target).Coordinates) + _random.NextFloat(-180f, 180f);
        var orb = _ai.ShootProjectile(ent, ent.Comp.FrostOrb, angle, ent.Comp.FrostOrbsSpeed);
        var homing = EnsureComp<IcemoonHomingProjectileComponent>(orb);
        homing.Target = target;
        homing.Shooter = ent;
        homing.BurstAt = _timing.CurTime + ent.Comp.BurstDelay;
        homing.Shrapnel = ent.Comp.IceBlast;
        _ai.Schedule(ent, delay, () => FrostOrbs(ent, target, remaining - 1, delay, done));
    }

    /// <summary>rapid_fire: снежки очередью раз в 0.1 с с разбросом.</summary>
    private void MachineGun(Entity<IcemoonFrostMinerComponent> ent, EntityUid target, int remaining, float spread, float speed, Action done)
    {
        if (remaining <= 0 || TerminatingOrDeleted(target))
        {
            done();
            return;
        }
        var angle = _ai.ByondAngle(Transform(ent).Coordinates, Transform(target).Coordinates);
        _ai.ShootProjectile(ent, ent.Comp.Snowball, angle + _random.NextFloat(-spread, spread), speed);
        _ai.Schedule(ent, ent.Comp.MachineGunSeconds, () => MachineGun(ent, target, remaining - 1, spread, speed, done));
    }

    /// <summary>shotgun_blast/pattern: чередующиеся веера ледяных зарядов раз в 0.8 с.</summary>
    private void IceShotgun(Entity<IcemoonFrostMinerComponent> ent, EntityUid target, float[][] patterns, int remaining, float speed, Action done)
    {
        if (remaining <= 0 || TerminatingOrDeleted(target))
        {
            done();
            return;
        }
        var angle = _ai.ByondAngle(Transform(ent).Coordinates, Transform(target).Coordinates);
        foreach (var spread in patterns[remaining % patterns.Length])
            _ai.ShootProjectile(ent, ent.Comp.IceBlast, angle + spread, speed);
        _ai.Schedule(ent, ent.Comp.IceShotgunSeconds, () => IceShotgun(ent, target, patterns, remaining - 1, speed, done));
    }

    /// <summary>lifesteal 50 и knockback: удар лечит шахтёра и отбрасывает цель.</summary>
    private void OnMinerMelee(Entity<IcemoonFrostMinerComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;
        _ai.Heal(ent, ent.Comp.MinerMeleeAmount);
        var origin = _transform.GetMapCoordinates(ent).Position;
        foreach (var hit in args.HitEntities)
        {
            if (!HasComp<MobStateComponent>(hit))
                continue;
            var dir = _transform.GetMapCoordinates(hit).Position - origin;
            if (dir.LengthSquared() > 0.01f)
                _throwing.TryThrow(hit, dir.Normalized() * 7f, ent.Comp.MinerMeleeBaseThrowSpeed, ent);
        }
    }

    /// <summary>death(): одна из трёх наград.</summary>
    private void OnMinerDeath(Entity<IcemoonFrostMinerComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;
        if (ent.Comp.Loot.Count > 0)
            Spawn(_random.Pick(ent.Comp.Loot), Transform(ent).Coordinates);
        _loot.OnMinerDied(ent);
    }

    #endregion

    #region Кровь вендиго

    private void OnBloodUse(Entity<IcemoonWendigoBloodComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !TryComp<PolymorphableComponent>(args.User, out var polymorphable))
            return;
        args.Handled = true;
        _polymorph.CreatePolymorphAction(ent.Comp.Polymorph, (args.User, polymorphable));
        _popup.PopupEntity(Loc.GetString("imperial-wendigo-blood-drink"), args.User, args.User, PopupType.LargeCaution);
        _ai.PlaySound(new SoundPathSpecifier("/Audio/Items/drink.ogg"), Transform(args.User).Coordinates);
        QueueDel(ent);
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        // Шаги вендиго: каждый шаг — маленькая ударная волна (stomp_range 1).
        var wendigos = EntityQueryEnumerator<IcemoonWendigoComponent>();
        while (wendigos.MoveNext(out var uid, out var wendigo))
        {
            if (!_mobState.IsAlive(uid) || !_ai.TryGetTile(uid, out _, out var tile))
                continue;
            if (wendigo.LastTile is { } last && last != tile)
                Slam((uid, wendigo), 1, 8, null);
            wendigo.LastTile = tile;
        }

        var curving = EntityQueryEnumerator<IcemoonCurvingProjectileComponent, PhysicsComponent>();
        while (curving.MoveNext(out var uid, out var curve, out var body))
        {
            var velocity = body.LinearVelocity;
            if (velocity.LengthSquared() < 0.01f)
                continue;
            var rotated = new Angle(MathHelper.DegreesToRadians(curve.TurnRate * frameTime)).RotateVec(velocity);
            _physics.SetLinearVelocity(uid, rotated, body: body);
            _transform.SetWorldRotation(uid, rotated.ToWorldAngle());
        }

        var homing = EntityQueryEnumerator<IcemoonHomingProjectileComponent, PhysicsComponent>();
        while (homing.MoveNext(out var uid, out var orb, out var body))
        {
            if (orb.BurstAt is { } burst && now >= burst)
            {
                orb.BurstAt = null;
                if (orb.Shrapnel is { } shrapnel && orb.Shooter is { } shooter && !TerminatingOrDeleted(shooter))
                {
                    var from = Transform(uid).Coordinates;
                    foreach (var angle in new[] { 0f, 60f, 120f, 180f, 240f, 300f })
                        _ai.ShootProjectile(shooter, shrapnel, angle + _random.NextFloat(-60f, 60f), ShockwaveSpeed * 0.66f, from);
                }
                QueueDel(uid);
                continue;
            }

            if (orb.Target is not { } target || TerminatingOrDeleted(target))
                continue;
            var velocity = body.LinearVelocity;
            var desired = _transform.GetMapCoordinates(target).Position - _transform.GetMapCoordinates(uid).Position;
            if (velocity.LengthSquared() < 0.01f || desired.LengthSquared() < 0.01f)
                continue;
            var current = velocity.ToWorldAngle();
            var wanted = desired.ToWorldAngle();
            var diff = Angle.ShortestDistance(current, wanted);
            var maxTurn = MathHelper.DegreesToRadians(orb.TurnRate * frameTime);
            var turn = Math.Clamp(diff.Theta, -maxTurn, maxTurn);
            var newVelocity = new Angle(turn).RotateVec(velocity);
            _physics.SetLinearVelocity(uid, newVelocity, body: body);
        }
    }
}
