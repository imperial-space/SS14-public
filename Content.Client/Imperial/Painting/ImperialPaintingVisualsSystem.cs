using System.Numerics;
using Content.Shared.Imperial.Painting;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Containers;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client.Imperial.Painting;

/// <summary>update_overlays() холста и рамки: картина рисуется текстурой из пикселей.</summary>
public sealed class ImperialPaintingVisualsSystem : EntitySystem
{
    [Dependency] private readonly IClyde _clyde = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    private static readonly ResPath SmallRsi = new("/Textures/Imperial/Painting/artstuff.rsi");
    private static readonly ResPath LargeRsi = new("/Textures/Imperial/Painting/artstuff_large.rsi");

    private readonly HashSet<EntityUid> _dirty = new();
    private readonly Dictionary<EntityUid, (int Hash, Texture Texture)> _textures = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialCanvasComponent, ComponentStartup>((uid, _, _) => MarkCanvas(uid));
        SubscribeLocalEvent<ImperialCanvasComponent, AfterAutoHandleStateEvent>((uid, _, _) => MarkCanvas(uid));
        SubscribeLocalEvent<ImperialCanvasComponent, ComponentShutdown>((uid, _, _) => _textures.Remove(uid));
        SubscribeLocalEvent<ImperialPaintingFrameComponent, ComponentStartup>((uid, _, _) => _dirty.Add(uid));
        SubscribeLocalEvent<ImperialPaintingFrameComponent, EntInsertedIntoContainerMessage>((uid, _, _) => _dirty.Add(uid));
        SubscribeLocalEvent<ImperialPaintingFrameComponent, EntRemovedFromContainerMessage>((uid, _, _) => _dirty.Add(uid));
    }

    private void MarkCanvas(EntityUid uid)
    {
        _dirty.Add(uid);
        if (_container.TryGetContainingContainer(uid, out var container) && HasComp<ImperialPaintingFrameComponent>(container.Owner))
            _dirty.Add(container.Owner);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_dirty.Count == 0)
            return;

        foreach (var uid in _dirty)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<SpriteComponent>(uid, out var sprite))
                continue;
            if (TryComp<ImperialCanvasComponent>(uid, out var canvas))
                UpdateCanvas((uid, canvas, sprite));
            else if (TryComp<ImperialPaintingFrameComponent>(uid, out var frame))
                UpdateFrame((uid, frame, sprite));
        }
        _dirty.Clear();
    }

    /// <summary>Текстура картины: generated_icon.</summary>
    public Texture? GetTexture(EntityUid uid, ImperialCanvasComponent canvas)
    {
        if (canvas.Pixels.Count != canvas.Width * canvas.Height || canvas.Width <= 0)
            return null;

        var hash = canvas.Width;
        foreach (var pixel in canvas.Pixels)
            hash = HashCode.Combine(hash, pixel);
        if (_textures.TryGetValue(uid, out var cached) && cached.Hash == hash)
            return cached.Texture;

        using var image = new Image<Rgba32>(canvas.Width, canvas.Height);
        for (var i = 0; i < canvas.Pixels.Count; i++)
        {
            var c = canvas.Pixels[i];
            image[i % canvas.Width, i / canvas.Width] = new Rgba32(c.R, c.G, c.B, 1f);
        }

        var texture = _clyde.LoadTextureFromImage(image);
        _textures[uid] = (hash, texture);
        return texture;
    }

    private void UpdateCanvas(Entity<ImperialCanvasComponent, SpriteComponent> ent)
    {
        var (uid, canvas, sprite) = ent;
        var iconSize = canvas.Large ? 64 : 32;

        // wip-клякса, пока картина не закончена.
        if (_sprite.LayerMapTryGet((uid, sprite), ImperialPaintingVisualLayers.Wip, out var wip, false))
        {
            _sprite.LayerSetVisible((uid, sprite), wip, canvas.Used && !canvas.Finalized);
            _sprite.LayerSetOffset((uid, sprite), wip, new Vector2(1, 1) / 32f);
        }

        var texture = canvas.Finalized ? GetTexture(uid, canvas) : null;
        var layer = EnsureTextureLayer((uid, sprite), ImperialPaintingVisualLayers.Painting);
        _sprite.LayerSetTexture((uid, sprite), layer, texture);
        _sprite.LayerSetVisible((uid, sprite), layer, texture != null);
        _sprite.LayerSetOffset((uid, sprite), layer,
            new Vector2(canvas.PaintingOffset.X + canvas.Width / 2f - iconSize / 2f, canvas.PaintingOffset.Y + canvas.Height / 2f - iconSize / 2f) / 32f);
    }

    private void UpdateFrame(Entity<ImperialPaintingFrameComponent, SpriteComponent> ent)
    {
        var (uid, _, sprite) = ent;
        Entity<ImperialCanvasComponent>? canvas = null;
        if (_container.TryGetContainer(uid, ImperialPaintingFrameComponent.ContainerId, out var container)
            && container.ContainedEntities.Count > 0
            && TryComp<ImperialCanvasComponent>(container.ContainedEntities[0], out var comp))
            canvas = (container.ContainedEntities[0], comp);

        var texture = canvas is { } c ? GetTexture(c.Owner, c.Comp) : null;
        if (_sprite.LayerMapTryGet((uid, sprite), ImperialPaintingVisualLayers.Empty, out var empty, false))
            _sprite.LayerSetVisible((uid, sprite), empty, texture == null);

        var painting = EnsureTextureLayer((uid, sprite), ImperialPaintingVisualLayers.Painting);
        _sprite.LayerSetTexture((uid, sprite), painting, texture);
        _sprite.LayerSetVisible((uid, sprite), painting, texture != null);

        if (!_sprite.LayerMapTryGet((uid, sprite), ImperialPaintingVisualLayers.Frame, out var frameLayer, false))
        {
            frameLayer = _sprite.AddLayer((uid, sprite), new SpriteSpecifier.Rsi(SmallRsi, "11x11frame_simple"));
            _sprite.LayerMapSet((uid, sprite), ImperialPaintingVisualLayers.Frame, frameLayer);
        }
        _sprite.LayerSetVisible((uid, sprite), frameLayer, texture != null);

        if (canvas is not { } framed || texture == null)
            return;

        var iconSize = framed.Comp.Large ? 64 : 32;
        _sprite.LayerSetOffset((uid, sprite), painting,
            new Vector2(framed.Comp.FramedOffset.X + framed.Comp.Width / 2f - 16, framed.Comp.FramedOffset.Y + framed.Comp.Height / 2f - 16) / 32f);
        _sprite.LayerSetSprite((uid, sprite), frameLayer,
            new SpriteSpecifier.Rsi(framed.Comp.Large ? LargeRsi : SmallRsi, $"{framed.Comp.SizeState}frame_{framed.Comp.FrameType}"));
        _sprite.LayerSetOffset((uid, sprite), frameLayer, new Vector2(iconSize / 2f - 16, iconSize / 2f - 16) / 32f);
    }

    private int EnsureTextureLayer(Entity<SpriteComponent> sprite, Enum key)
    {
        if (_sprite.LayerMapTryGet((sprite, sprite.Comp), key, out var index, false))
            return index;
        index = _sprite.AddTextureLayer((sprite, sprite.Comp), (Texture?) null);
        _sprite.LayerMapSet((sprite, sprite.Comp), key, index);
        return index;
    }
}
