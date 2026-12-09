using Content.Shared.Imperial.Beekeeping;
using Robust.Client.GameObjects;

namespace Content.Client.Imperial.Beekeeping;

/// <summary>generate_bee_visuals() и honeycomb/update_overlays(): цвет полосок пчелы и мёда.</summary>
public sealed class ImperialBeekeepingVisualsSystem : EntitySystem
{
    [Dependency] private readonly SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialBeeComponent, ComponentStartup>((uid, comp, _) => UpdateBee(uid, comp));
        SubscribeLocalEvent<ImperialBeeComponent, AfterAutoHandleStateEvent>((uid, comp, _) => UpdateBee(uid, comp));
        SubscribeLocalEvent<ImperialHoneycombComponent, ComponentStartup>((uid, comp, _) => UpdateComb(uid, comp));
        SubscribeLocalEvent<ImperialHoneycombComponent, AfterAutoHandleStateEvent>((uid, comp, _) => UpdateComb(uid, comp));
    }

    private void UpdateBee(EntityUid uid, ImperialBeeComponent bee)
    {
        if (TryComp<SpriteComponent>(uid, out var sprite)
            && _sprite.LayerMapTryGet((uid, sprite), ImperialBeeVisualLayers.Stripes, out var layer, false))
            _sprite.LayerSetColor((uid, sprite), layer, bee.Color);
    }

    private void UpdateComb(EntityUid uid, ImperialHoneycombComponent comb)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite)
            || !_sprite.LayerMapTryGet((uid, sprite), ImperialBeeVisualLayers.Honey, out var layer, false))
            return;

        // Обычный мёд — свой спрайт, с реагентом — серый, окрашенный цветом реагента.
        if (comb.HoneyColor is { } color)
        {
            _sprite.LayerSetRsiState((uid, sprite), layer, "greyscale_honey");
            _sprite.LayerSetColor((uid, sprite), layer, color);
        }
        else
        {
            _sprite.LayerSetRsiState((uid, sprite), layer, "honey");
            _sprite.LayerSetColor((uid, sprite), layer, Color.White);
        }
    }
}
