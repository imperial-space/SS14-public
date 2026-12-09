using Content.Server.Resist;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode;
using Content.Shared.Electrocution;
using Content.Shared.Humanoid;
using Content.Shared.Imperial.SmallEffects;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Rotation;
using Content.Shared.Standing;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.SmallEffects;

/// <summary>Метка на всех, кто умеет стоять и лежать: через неё ловятся DownedEvent и DisarmedEvent.</summary>
[RegisterComponent]
public sealed partial class ImperialSmallEffectsComponent : Component
{
    [DataField]
    public float DownedChance = 0.5f;
}

/// <summary>
/// Мелкие эффекты TG: скелет при ударе током, падение на случайный бок, покачивание после толчка
/// и тряска шкафа, из которого выбираются.
/// </summary>
public sealed class ImperialSmallEffectsSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedRotationVisualsSystem _rotation = default!;
    [Dependency] private readonly StandingStateSystem _standing = default!;

    private static readonly TimeSpan ShakeInterval = TimeSpan.FromSeconds(1);

    private TimeSpan _nextShake;

    public override void Initialize()
    {
        base.Initialize();

        EntityManager.EntityInitialized += OnEntityInitialized;
        SubscribeLocalEvent<ElectrocutedEvent>(OnElectrocuted);
        SubscribeLocalEvent<ImperialSmallEffectsComponent, DownedEvent>(OnDowned);
        SubscribeLocalEvent<ImperialSmallEffectsComponent, DisarmedEvent>(OnDisarmed);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        EntityManager.EntityInitialized -= OnEntityInitialized;
    }

    private void OnEntityInitialized(Entity<MetaDataComponent> ent)
    {
        if (HasComp<StandingStateComponent>(ent) && HasComp<MobStateComponent>(ent))
            EnsureComp<ImperialSmallEffectsComponent>(ent);
    }

    private void Play(EntityUid uid, ImperialSmallEffect effect)
    {
        RaiseNetworkEvent(new ImperialSmallEffectMessage(GetNetEntity(uid), effect), Filter.Pvs(uid, entityManager: EntityManager));
    }

    /// <summary>electrocute_act() → electrocution_animation(4 SECONDS) у людей.</summary>
    private void OnElectrocuted(ElectrocutedEvent args)
    {
        if (HasComp<HumanoidProfileComponent>(args.TargetUid))
            Play(args.TargetUid, ImperialSmallEffect.Electrocuted);
    }

    /// <summary>set_lying_angle(pick(LYING_ANGLE_EAST, LYING_ANGLE_WEST)): падают то на один бок, то на другой.</summary>
    private void OnDowned(Entity<ImperialSmallEffectsComponent> ent, ref DownedEvent args)
    {
        if (TryComp<BuckleComponent>(ent, out var buckle) && buckle.Buckled)
            return;
        if (!TryComp<RotationVisualsComponent>(ent, out var rotation))
            return;

        _rotation.SetHorizontalAngle((ent, rotation), _random.Prob(ent.Comp.DownedChance) ? rotation.DefaultRotation : rotation.DefaultRotation + Angle.FromDegrees(180));
    }

    /// <summary>Толчок (shove) TG вешает staggered с покачиванием.</summary>
    private void OnDisarmed(Entity<ImperialSmallEffectsComponent> ent, ref DisarmedEvent args)
    {
        if (_mobState.IsAlive(ent) && !_standing.IsDown(ent.Owner))
            Play(ent, ImperialSmallEffect.Stagger);
    }

    /// <summary>check_if_shake(): пока кто-то внутри выбирается, шкаф трясётся раз в секунду.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextShake)
            return;
        _nextShake = now + ShakeInterval;

        var query = EntityQueryEnumerator<ResistLockerComponent>();
        while (query.MoveNext(out var uid, out var resist))
        {
            if (resist.IsResisting)
                Play(uid, ImperialSmallEffect.Shake);
        }
    }
}
