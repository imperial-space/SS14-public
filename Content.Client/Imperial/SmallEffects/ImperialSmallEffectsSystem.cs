using System.Numerics;
using Content.Shared.Hands.Components;
using Content.Shared.Imperial.SmallEffects;
using Content.Shared.Item;
using Content.Shared.Throwing;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Animations;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Prototypes;

namespace Content.Client.Imperial.SmallEffects;

/// <summary>
/// Клиентская часть мелких эффектов TG: electrocution_animation, Shake, do_stagger_animation и do_drop_animation.
/// </summary>
public sealed class ImperialSmallEffectsSystem : EntitySystem
{
    [Dependency] private readonly IEyeManager _eye = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly AnimationPlayerSystem _animation = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private const string ShakeKey = "imperial-shake";
    private const string StaggerKey = "imperial-stagger";
    private const string DropKey = "imperial-drop";
    private const float Pixel = 1f / 32f;

    private static readonly TimeSpan ElectrocutionTime = TimeSpan.FromSeconds(4);

    /// <summary>Чтобы переигранное предсказание не запускало анимацию броска дважды.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _recentDrops = new();

    /// <summary>Скелеты удара током и их цели: оверлей повторяет за целью падение, сдвиги и масштаб спрайта.</summary>
    private readonly List<(EntityUid Overlay, EntityUid Target)> _overlays = new();

    private static readonly EntProtoId ImperialElectrocutedOverlay = "ImperialElectrocutedOverlay";

    private static readonly TimeSpan LengthDelay = TimeSpan.FromSeconds(0.4);
    private static readonly TimeSpan LengthDelay2 = TimeSpan.FromSeconds(0.8);
    private static readonly TimeSpan ParentChangedDelay = TimeSpan.FromSeconds(0.5);

    private const float ParentChangedChance = 0.5f;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        for (var i = _overlays.Count - 1; i >= 0; i--)
        {
            var (overlay, target) = _overlays[i];
            if (Deleted(overlay) || !TryComp<SpriteComponent>(target, out var targetSprite))
            {
                if (!Deleted(overlay))
                    QueueDel(overlay);
                _overlays.RemoveAt(i);
                continue;
            }

            SyncOverlay(overlay, (target, targetSprite));
        }
    }

    private void SyncOverlay(EntityUid overlay, Entity<SpriteComponent> target)
    {
        if (!TryComp<SpriteComponent>(overlay, out var sprite))
            return;

        // Цель могли перекинуть в контейнер или на другую сетку — держимся за неё.
        var xform = Transform(overlay);
        if (xform.ParentUid != target.Owner)
            _transform.SetCoordinates(overlay, new EntityCoordinates(target, Vector2.Zero));

        _sprite.SetRotation((overlay, sprite), target.Comp.Rotation);
        _sprite.SetOffset((overlay, sprite), target.Comp.Offset);
        _sprite.SetScale((overlay, sprite), target.Comp.Scale);
        _sprite.SetVisible((overlay, sprite), target.Comp.Visible);
    }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<ImperialSmallEffectMessage>(OnEffect);
        SubscribeLocalEvent<EntParentChangedMessage>(OnParentChanged);
    }

    private void OnEffect(ImperialSmallEffectMessage msg)
    {
        var uid = GetEntity(msg.Entity);
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        switch (msg.Effect)
        {
            case ImperialSmallEffect.Electrocuted:
                Electrocute((uid, sprite));
                break;
            case ImperialSmallEffect.Shake:
                Shake((uid, sprite));
                break;
            case ImperialSmallEffect.Stagger:
                Stagger((uid, sprite));
                break;
        }
    }

    /// <summary>add_atom_colour(COLOR_BLACK) и оверлей electrocuted_base на 4 секунды.</summary>
    private void Electrocute(Entity<SpriteComponent> ent)
    {
        var overlay = SpawnAttachedTo(ImperialElectrocutedOverlay, new EntityCoordinates(ent, Vector2.Zero));
        _overlays.Add((overlay, ent.Owner));
        SyncOverlay(overlay, ent);

        var oldColor = ent.Comp.Color;
        if (oldColor != Color.Black)
            _sprite.SetColor(ent.AsNullable(), Color.Black);

        var uid = ent.Owner;
        Robust.Shared.Timing.Timer.Spawn(ElectrocutionTime, () =>
        {
            if (TryComp<SpriteComponent>(uid, out var sprite) && sprite.Color == Color.Black && oldColor != Color.Black)
                _sprite.SetColor((uid, sprite), oldColor);
        });
    }

    /// <summary>Shake(2, 1, 0.3 SECONDS, 0.1 SECONDS): случайный сдвиг на пару пикселей и обратно.</summary>
    private void Shake(Entity<SpriteComponent> ent)
    {
        if (_animation.HasRunningAnimation(ent, ShakeKey))
            return;

        var origin = ent.Comp.Offset;
        var track = new AnimationTrackComponentProperty
        {
            ComponentType = typeof(SpriteComponent),
            Property = nameof(SpriteComponent.Offset),
            InterpolationMode = AnimationInterpolationMode.Linear,
        };
        track.KeyFrames.Add(new AnimationTrackProperty.KeyFrame(origin, 0f));
        for (var i = 0; i < 3; i++)
        {
            var shift = new Vector2(_random.Next(-2, 3), _random.Next(-1, 2)) * Pixel;
            track.KeyFrames.Add(new AnimationTrackProperty.KeyFrame(origin + shift, 0.1f));
        }
        track.KeyFrames.Add(new AnimationTrackProperty.KeyFrame(origin, 0.1f));

        _animation.Play(ent.Owner, new Animation { Length = LengthDelay, AnimationTracks = { track } }, ShakeKey);
    }

    /// <summary>do_stagger_animation(): +3, −6, +3 пикселя по горизонтали.</summary>
    private void Stagger(Entity<SpriteComponent> ent)
    {
        if (_animation.HasRunningAnimation(ent, StaggerKey))
            return;

        var origin = ent.Comp.Offset;
        var right = ScreenToSprite(ent, new Vector2(3 * Pixel, 0));
        var track = new AnimationTrackComponentProperty
        {
            ComponentType = typeof(SpriteComponent),
            Property = nameof(SpriteComponent.Offset),
            InterpolationMode = AnimationInterpolationMode.Cubic,
            KeyFrames =
            {
                new AnimationTrackProperty.KeyFrame(origin, 0f),
                new AnimationTrackProperty.KeyFrame(origin + right, 0.2f),
                new AnimationTrackProperty.KeyFrame(origin - right, 0.4f),
                new AnimationTrackProperty.KeyFrame(origin, 0.2f),
            },
        };

        _animation.Play(ent.Owner, new Animation { Length = LengthDelay2, AnimationTracks = { track } }, StaggerKey);
    }

    /// <summary>Сдвиг в экранных координатах → смещение спрайта с учётом поворота камеры и сущности.</summary>
    private Vector2 ScreenToSprite(Entity<SpriteComponent> ent, Vector2 screen)
    {
        var eyeRot = _eye.CurrentEye.Rotation;
        var world = (-eyeRot).RotateVec(screen);
        var spriteRot = ent.Comp.NoRotation ? -eyeRot : _transform.GetWorldRotation(ent);
        return (-spriteRot).RotateVec(world);
    }

    /// <summary>
    /// do_drop_animation(): выпавший или положенный из рук предмет не появляется на месте мгновенно,
    /// а коротко перелетает из рук владельца с небольшой дугой и замедлением в конце.
    /// В отличие от TG без проявления из прозрачности: в SS14 оно выглядело как телепорт.
    /// </summary>
    private void OnParentChanged(ref EntParentChangedMessage args)
    {
        if (_timing.InPrediction && !_timing.IsFirstTimePredicted)
            return;

        var uid = args.Entity;
        if (args.OldParent is not { } oldParent || !HasComp<HandsComponent>(oldParent) || !HasComp<ItemComponent>(uid)
            || HasComp<ThrownItemComponent>(uid) || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var xform = args.Transform;
        if (xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid)
            return;

        var now = _timing.CurTime;
        if (_recentDrops.TryGetValue(uid, out var last) && now - last < ParentChangedDelay)
            return;
        _recentDrops[uid] = now;
        if (_recentDrops.Count > 256)
            _recentDrops.Clear();

        if (_animation.HasRunningAnimation(uid, DropKey) || Deleted(oldParent))
            return;

        // Откуда летит: от владельца (чуть выше центра — где руки) к месту, куда предмет положили.
        var spriteRot = sprite.NoRotation ? -_eye.CurrentEye.Rotation : _transform.GetWorldRotation(xform);
        var delta = _transform.GetWorldPosition(oldParent) - _transform.GetWorldPosition(xform);
        var hands = (-spriteRot).RotateVec((-_eye.CurrentEye.Rotation).RotateVec(new Vector2(0, 4 * Pixel)));
        var from = (-spriteRot).RotateVec(delta) + hands;

        // Совсем рядом с ногами — просто «плюхается», без полёта.
        var distance = delta.Length();
        var time = distance < 0.3f ? 0.12f : Math.Clamp(0.12f + distance * 0.08f, 0.15f, 0.25f);
        var arc = (-spriteRot).RotateVec((-_eye.CurrentEye.Rotation).RotateVec(new Vector2(0, Math.Min(distance, 1f) * 6 * Pixel)));

        var offset = sprite.Offset;
        var rotation = sprite.Rotation;
        var scale = sprite.Scale;
        var turn = Angle.FromDegrees(_random.Prob(ParentChangedChance) ? 15 : -15);

        var offsetTrack = EasedTrack(nameof(SpriteComponent.Offset), time,
            t => offset + from * (1 - t) + arc * (4 * t * (1 - t)));
        var rotationTrack = EasedTrack(nameof(SpriteComponent.Rotation), time,
            t => new Angle(rotation.Theta + turn.Theta * (1 - t)));
        var scaleTrack = EasedTrack(nameof(SpriteComponent.Scale), time,
            t => scale * (0.85f + 0.15f * t));

        _animation.Play(uid, new Animation
        {
            Length = TimeSpan.FromSeconds(time),
            AnimationTracks = { offsetTrack, rotationTrack, scaleTrack },
        }, DropKey);
    }

    /// <summary>CUBIC_EASING (ease-out) ключевыми кадрами с линейной интерполяцией между ними.</summary>
    private static AnimationTrackComponentProperty EasedTrack(string property, float time, Func<float, object> value)
    {
        const int steps = 6;
        var track = new AnimationTrackComponentProperty
        {
            ComponentType = typeof(SpriteComponent),
            Property = property,
            InterpolationMode = AnimationInterpolationMode.Linear,
        };

        track.KeyFrames.Add(new AnimationTrackProperty.KeyFrame(value(0f), 0f));
        for (var i = 1; i <= steps; i++)
        {
            var x = i / (float) steps;
            var eased = 1 - MathF.Pow(1 - x, 3);
            track.KeyFrames.Add(new AnimationTrackProperty.KeyFrame(value(eased), time / steps));
        }

        return track;
    }
}
