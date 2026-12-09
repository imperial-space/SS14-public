using System.Linq;
using System.Numerics;
using Content.Shared.Imperial.Statues;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client.Imperial.Statues;

/// <summary>
/// /obj/structure/statue/custom/set_visuals(): облик образца в оттенках серого, окрашенный цветом материала,
/// поверх пьедестала.
/// </summary>
public sealed class ImperialStatuesVisualsSystem : EntitySystem
{
    [Dependency] private readonly SpriteSystem _sprite = default!;

    private static readonly SpriteSpecifier Pedestal = new SpriteSpecifier.Rsi(new ResPath("/Textures/Imperial/Statues/statue.rsi"), "base");

    /// <summary>Статуи, ждущие облика; true — облик взят с прототипа, образец ещё может появиться.</summary>
    private readonly Dictionary<EntityUid, bool> _pending = new();
    private float _retry;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialCustomStatueComponent, ComponentStartup>((uid, _, _) => _pending[uid] = false);
        SubscribeLocalEvent<ImperialCustomStatueComponent, AfterAutoHandleStateEvent>((uid, _, _) => _pending[uid] = false);
        SubscribeLocalEvent<ImperialCustomStatueComponent, ComponentShutdown>((uid, _, _) => _pending.Remove(uid));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_pending.Count == 0)
            return;

        _retry -= frameTime;
        var retryFallbacks = _retry <= 0;
        if (retryFallbacks)
            _retry = 2f;

        foreach (var (uid, fallback) in new Dictionary<EntityUid, bool>(_pending))
        {
            if (fallback && !retryFallbacks)
                continue;
            if (TerminatingOrDeleted(uid) || !TryComp<ImperialCustomStatueComponent>(uid, out var statue) || !TryComp<SpriteComponent>(uid, out var sprite))
            {
                _pending.Remove(uid);
                continue;
            }

            var source = statue.Source is { } net && TryGetEntity(net, out var src) && HasComp<SpriteComponent>(src) ? src : null;
            if (fallback && source == null)
                continue;

            if (Apply((uid, statue, sprite), source))
            {
                if (source != null || statue.Source == null)
                    _pending.Remove(uid);
                else
                    _pending[uid] = true;
            }
        }
    }

    private bool Apply(Entity<ImperialCustomStatueComponent, SpriteComponent> ent, EntityUid? source)
    {
        var (uid, statue, sprite) = ent;
        EntityUid? dummy = null;
        if (source == null)
        {
            if (statue.Model is not { } model)
                return false;
            dummy = Spawn(model, MapCoordinates.Nullspace);
            source = dummy;
        }

        if (!TryComp<SpriteComponent>(source, out var sourceSprite))
        {
            if (dummy != null)
                Del(dummy.Value);
            return false;
        }

        _sprite.CopySprite((source.Value, sourceSprite), (uid, sprite));
        if (dummy != null)
            Del(dummy.Value);

        // Серый камень цвета материала: Greyscale, затем модуляция цветом спрайта.
        for (var i = 0; i < sprite.AllLayers.Count(); i++)
        {
            sprite.LayerSetShader(i, "Greyscale");
            _sprite.LayerSetColor((uid, sprite), i, Color.White);
        }

        var pedestal = _sprite.AddLayer((uid, sprite), Pedestal, 0);
        sprite.LayerSetShader(pedestal, "Greyscale");
        _sprite.SetColor((uid, sprite), statue.Color);
        _sprite.SetOffset((uid, sprite), Vector2.Zero);
        _sprite.SetScale((uid, sprite), Vector2.One);
        _sprite.SetRotation((uid, sprite), Angle.Zero);
        _sprite.SetDrawDepth((uid, sprite), (int) DrawDepth.Objects);
        _sprite.SetVisible((uid, sprite), true);
        return true;
    }
}
