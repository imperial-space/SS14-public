using Content.Shared.Imperial.Kitchen;
using Robust.Client.GameObjects;

namespace Content.Client.Imperial.Kitchen;

/// <summary>
/// Кастрюля на конфорке плиты: сама кастрюля, зеркало супа цветом содержимого и пар при кипении.
/// </summary>
public sealed class ImperialStoveVisualsSystem : VisualizerSystem<ImperialStoveComponent>
{
    private const string PotLayer = "stove_pot";
    private const string FillLayer = "stove_pot_fill";
    private const string SteamLayer = "stove_steam";

    /// <summary>Непрозрачность зеркала супа при почти пустой кастрюле.</summary>
    private const float MinFillAlpha = 0.55f;

    protected override void OnAppearanceChange(EntityUid uid, ImperialStoveComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        var ent = (uid, sprite);
        AppearanceSystem.TryGetData<bool>(uid, ImperialKitchenVisuals.StovePot, out var hasPot, args.Component);
        AppearanceSystem.TryGetData<float>(uid, ImperialKitchenVisuals.StovePotFill, out var fill, args.Component);
        AppearanceSystem.TryGetData<Color>(uid, ImperialKitchenVisuals.StovePotColor, out var color, args.Component);
        AppearanceSystem.TryGetData<bool>(uid, ImperialKitchenVisuals.StoveBoiling, out var boiling, args.Component);

        if (SpriteSystem.LayerMapTryGet(ent, PotLayer, out var pot, false))
            SpriteSystem.LayerSetVisible(ent, pot, hasPot);

        if (SpriteSystem.LayerMapTryGet(ent, FillLayer, out var fillLayer, false))
        {
            var visible = hasPot && fill > 0f;
            SpriteSystem.LayerSetVisible(ent, fillLayer, visible);
            if (visible)
                SpriteSystem.LayerSetColor(ent, fillLayer, color.WithAlpha(MinFillAlpha + (1f - MinFillAlpha) * fill));
        }

        if (SpriteSystem.LayerMapTryGet(ent, SteamLayer, out var steam, false))
            SpriteSystem.LayerSetVisible(ent, steam, hasPot && boiling);
    }
}
