using System.Numerics;
using Content.Shared.Buckle.Components;
using Content.Shared.Imperial.ImperialVehicle;
using Content.Shared.Imperial.ImperialVehicle.Components;

namespace Content.Shared.Imperial.Vehicles;

/// <summary>
/// Сажает ездока на место седла для текущего направления транспорта.
/// Работает после <see cref="SharedImperialVehicleSystem"/>, которая ставит ездока в центр.
/// </summary>
public sealed class ImperialRiderOffsetSystem : EntitySystem
{
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    /// <summary>Как SpriteComponent.DirectionBias (CVar render.sprite_direction_bias).</summary>
    private const double SpriteDirectionBias = -0.05;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialRiderOffsetComponent, StrappedEvent>(OnStrapped, after: [typeof(SharedImperialVehicleSystem)]);
        SubscribeLocalEvent<ImperialRiderOffsetComponent, MoveEvent>(OnMove);
    }

    private void OnStrapped(Entity<ImperialRiderOffsetComponent> ent, ref StrappedEvent args)
    {
        Apply(ent);
    }

    private void OnMove(Entity<ImperialRiderOffsetComponent> ent, ref MoveEvent args)
    {
        if (args.NewRotation != args.OldRotation)
            Apply(ent);
    }

    private void Apply(Entity<ImperialRiderOffsetComponent> ent)
    {
        if (!TryComp<ImperialVehicleComponent>(ent, out var vehicle) || vehicle.Rider is not { } rider)
            return;

        var rotation = _transform.GetWorldRotation(ent);
        var offset = ent.Comp.Offsets.GetValueOrDefault(SpriteDirection(rotation), Vector2.Zero);
        // Ездок — дочерняя сущность транспорта: экранное смещение переводим в его систему координат.
        _transform.SetLocalPosition(rider, (-rotation).RotateVec(offset));
    }

    /// <summary>
    /// Направление, которое покажет 4-направленный спрайт транспорта.
    /// Повторяет SpriteComponent.Layer.GetDirection: на диагоналях угол чуть смещается, иначе
    /// спрайт и место ездока расходятся (байк боком, а ездок сидит как при движении вниз).
    /// </summary>
    private static Direction SpriteDirection(Angle rotation)
    {
        var theta = rotation.Reduced().Theta;
        if (theta < 0)
            theta += Math.Tau;

        var mod = Math.Floor(theta / (Math.PI / 2)) % 2 - 0.5;
        var biased = theta + mod * SpriteDirectionBias;
        return ((int) Math.Round(biased / (Math.PI / 2)) % 4) switch
        {
            0 => Direction.South,
            1 => Direction.East,
            2 => Direction.North,
            _ => Direction.West,
        };
    }
}
