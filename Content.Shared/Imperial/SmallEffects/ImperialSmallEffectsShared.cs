using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.SmallEffects;

/// <summary>Мелкие визуальные эффекты TG, которые сервер просит проиграть клиентов.</summary>
[Serializable, NetSerializable]
public enum ImperialSmallEffect : byte
{
    /// <summary>electrocution_animation(): тело чернеет, сквозь него мигает скелет.</summary>
    Electrocuted,

    /// <summary>closet/check_if_shake(): шкаф трясётся, пока изнутри выбираются.</summary>
    Shake,

    /// <summary>do_stagger_animation(): покачнуться после толчка.</summary>
    Stagger,
}

[Serializable, NetSerializable]
public sealed class ImperialSmallEffectMessage(NetEntity entity, ImperialSmallEffect effect) : EntityEventArgs
{
    public readonly NetEntity Entity = entity;
    public readonly ImperialSmallEffect Effect = effect;
}

/// <summary>
/// client/Move() TG: если тащишь плотный предмет (ящик, шкаф, стул), после шага поворачиваешься к нему лицом.
/// Общая система, чтобы предсказание движения клиента не дёргало поворот.
/// </summary>
public sealed class ImperialPullFacingSystem : EntitySystem
{
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private EntityQuery<PhysicsComponent> _physicsQuery;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SharedPhysicsSystem));
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<PullerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var puller, out var xform))
        {
            if (puller.Pulling is not { } pulled || !HasComp<MobStateComponent>(uid))
                continue;

            // !ismob(P) && P.density: предметы и существа не разворачивают.
            if (HasComp<ItemComponent>(pulled) || HasComp<MobStateComponent>(pulled)
                || !_physicsQuery.TryComp(pulled, out var pulledBody) || !pulledBody.Hard || !pulledBody.CanCollide)
                continue;

            if (!_physicsQuery.TryComp(uid, out var body) || body.LinearVelocity.LengthSquared() < 0.01f)
                continue;

            var dir = _transform.GetWorldPosition(pulled) - _transform.GetWorldPosition(xform);
            if (dir.LengthSquared() < 0.01f)
                continue;

            // setDir(): только четыре стороны.
            var angle = Angle.FromDegrees(Math.Round(dir.ToWorldAngle().Degrees / 90) * 90);
            _transform.SetWorldRotation(uid, angle);
        }
    }
}
