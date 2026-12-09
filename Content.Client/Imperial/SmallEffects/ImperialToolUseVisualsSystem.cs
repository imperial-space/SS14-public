using System.Numerics;
using Content.Shared.DoAfter;
using Content.Shared.Tools.Components;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Animations;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;
using Robust.Shared.Prototypes;

namespace Content.Client.Imperial.SmallEffects;

/// <summary>
/// Как видно со стороны, что кто-то работает инструментом:
/// /datum/cogbar TG — шестерёнка над головой занятого делом (действие от секунды, не скрытое; самому себе не видна),
/// и do_item_attack_animation (ATTACK_ANIMATION_BLUNT) — уменьшенный инструмент «стучит» по цели в начале работы и раз в секунду.
/// </summary>
public sealed class ImperialToolUseVisualsSystem : EntitySystem
{
    [Dependency] private readonly IEyeManager _eye = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly AnimationPlayerSystem _animation = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    private const float Pixel = 1f / 32f;
    private const string FadeKey = "imperial-cog-fade";
    private const string HitKey = "imperial-tool-hit";

    /// <summary>do_after(): шестерёнка только у действий от секунды.</summary>
    private static readonly TimeSpan CogMinDelay = TimeSpan.FromSeconds(1);

    /// <summary>Как часто инструмент «стучит» по цели, пока идёт работа.</summary>
    private static readonly TimeSpan ToolPulse = TimeSpan.FromSeconds(1);

    /// <summary>COGBAR_ANIMATION_TIME: шестерёнка проявляется за полсекунды.</summary>
    private const float CogFadeTime = 0.5f;

    private readonly Dictionary<EntityUid, EntityUid> _cogs = new();
    private readonly Dictionary<(EntityUid User, ushort Index), TimeSpan> _nextPulse = new();
    private readonly HashSet<EntityUid> _busy = new();
    private readonly HashSet<(EntityUid User, ushort Index)> _seen = new();
    private readonly List<EntityUid> _toRemove = new();
    private readonly List<(EntityUid User, ushort Index)> _pulseRemove = new();

    private static readonly EntProtoId ImperialCogbar = "ImperialCogbar";
    private static readonly EntProtoId Clientsideclone = "clientsideclone";

    private static readonly TimeSpan LengthDelay = TimeSpan.FromSeconds(0.4);

    private const float AnimateToolHitChance = 0.5f;

    public override void Shutdown()
    {
        base.Shutdown();
        foreach (var cog in _cogs.Values)
            QueueDel(cog);
        _cogs.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;
        var local = _player.LocalEntity;
        _busy.Clear();
        _seen.Clear();

        var query = EntityQueryEnumerator<ActiveDoAfterComponent, DoAfterComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var comp, out var xform))
        {
            if (comp.DoAfters.Count == 0 || _container.IsEntityOrParentInContainer(uid, null, xform))
                continue;

            foreach (var doAfter in comp.DoAfters.Values)
            {
                if (doAfter.Cancelled || doAfter.Completed || doAfter.Args.Hidden)
                    continue;

                if (uid != local && doAfter.Args.Delay >= CogMinDelay)
                    _busy.Add(uid);

                ToolPulseFor(uid, doAfter, now);
            }
        }

        // Шестерёнки: у новых занятых — добавить, у закончивших — убрать.
        foreach (var uid in _busy)
        {
            if (!_cogs.ContainsKey(uid))
                _cogs[uid] = SpawnCog(uid);
        }

        _toRemove.Clear();
        foreach (var (uid, cog) in _cogs)
        {
            if (_busy.Contains(uid) && !Deleted(cog))
                continue;
            QueueDel(cog);
            _toRemove.Add(uid);
        }
        foreach (var uid in _toRemove)
            _cogs.Remove(uid);

        _pulseRemove.Clear();
        foreach (var key in _nextPulse.Keys)
        {
            if (!_seen.Contains(key))
                _pulseRemove.Add(key);
        }
        foreach (var key in _pulseRemove)
            _nextPulse.Remove(key);
    }

    private EntityUid SpawnCog(EntityUid user)
    {
        var cog = SpawnAttachedTo(ImperialCogbar, new EntityCoordinates(user, Vector2.Zero));
        if (TryComp<SpriteComponent>(cog, out var sprite) && TryComp<SpriteComponent>(user, out var userSprite))
        {
            // Над головой: по высоте спрайта занятого, как offset_y у крупных мобов.
            var height = _sprite.GetLocalBounds((user, userSprite)).Height;
            _sprite.SetOffset((cog, sprite), new Vector2(0, Math.Max(0.95f, height / 2f + 0.45f)));
        }

        _animation.Play(cog, new Animation
        {
            Length = TimeSpan.FromSeconds(CogFadeTime),
            AnimationTracks =
            {
                Track(nameof(SpriteComponent.Color), (Color.White.WithAlpha(0f), 0f), (Color.White, CogFadeTime)),
            },
        }, FadeKey);
        return cog;
    }

    /// <summary>Работа инструментом по чему-то другому: в начале и раз в секунду показываем удар инструментом.</summary>
    private void ToolPulseFor(EntityUid user, Shared.DoAfter.DoAfter doAfter, TimeSpan now)
    {
        var used = doAfter.Args.Used ?? GetEntity(doAfter.Args.NetUsed);
        var target = doAfter.Args.Target ?? GetEntity(doAfter.Args.NetTarget);
        if (used is not { } tool || target is not { } targetUid || targetUid == user || !tool.IsValid() || !targetUid.IsValid()
            || !HasComp<ToolComponent>(tool) || Deleted(targetUid) || !TryComp<SpriteComponent>(tool, out var toolSprite))
            return;

        var key = (user, doAfter.Index);
        _seen.Add(key);
        if (_nextPulse.TryGetValue(key, out var next) && now < next)
            return;
        _nextPulse[key] = now + ToolPulse;

        AnimateToolHit(user, targetUid, (tool, toolSprite));
    }

    /// <summary>
    /// animate_attack(ATTACK_ANIMATION_BLUNT): копия инструмента в половину размера появляется со стороны работающего,
    /// за 0.2 с подлетает к цели, уменьшаясь и бледнея, держится 0.1 с и гаснет за 0.1 с.
    /// </summary>
    private void AnimateToolHit(EntityUid user, EntityUid target, Entity<SpriteComponent> tool)
    {
        var clone = Spawn(Clientsideclone, _transform.GetMapCoordinates(target));
        var sprite = Comp<SpriteComponent>(clone);
        _sprite.CopySprite(tool.AsNullable(), (clone, sprite));
        sprite.NoRotation = true; // APPEARANCE_UI: не поворачивается вместе с миром
        _sprite.SetRotation((clone, sprite), Angle.Zero);
        _sprite.SetVisible((clone, sprite), true);
        _sprite.SetDrawDepth((clone, sprite), (int) Shared.DrawDepth.DrawDepth.Overlays);
        EnsureComp<TimedDespawnComponent>(clone).Lifetime = 0.5f;

        // get_dir(attacker, target) в экранных координатах: картинка выходит со стороны работающего.
        var world = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(user);
        var screen = _eye.CurrentEye.Rotation.RotateVec(world);
        float xSign = screen.X > 0.3f ? -1 : screen.X < -0.3f ? 1 : 0;
        float ySign = screen.Y > 0.3f ? -1 : screen.Y < -0.3f ? 1 : 0;
        if (xSign == 0 && ySign == 0)
        {
            ySign = 1;
            xSign = 0.25f * (_random.Prob(AnimateToolHitChance) ? 1 : -1);
        }

        var start = new Vector2(14 * xSign, 12 * ySign) * Pixel;
        var end = new Vector2(4 * xSign, 3 * ySign) * Pixel;
        var color = sprite.Color;
        var faded = color.WithAlpha(color.A * 175 / 255f);
        var scale = sprite.Scale * 0.5f;

        _animation.Play(clone, new Animation
        {
            Length = LengthDelay,
            AnimationTracks =
            {
                Track(nameof(SpriteComponent.Offset), (start, 0f), (end, 0.2f), (end, 0.2f)),
                Track(nameof(SpriteComponent.Scale), (scale, 0f), (scale * 0.75f, 0.2f), (scale * 0.75f, 0.2f)),
                Track(nameof(SpriteComponent.Color), (color, 0f), (faded, 0.2f), (faded, 0.1f), (color.WithAlpha(0f), 0.1f)),
            },
        }, HitKey);
    }

    private static AnimationTrackComponentProperty Track(string property, params (object Value, float Time)[] frames)
    {
        var track = new AnimationTrackComponentProperty
        {
            ComponentType = typeof(SpriteComponent),
            Property = property,
            InterpolationMode = AnimationInterpolationMode.Linear,
        };
        foreach (var (value, time) in frames)
            track.KeyFrames.Add(new AnimationTrackProperty.KeyFrame(value, time));
        return track;
    }
}
