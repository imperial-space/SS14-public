using System.Numerics;
using Content.Shared.Imperial.Plumbing;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.Imperial.Plumbing;

/// <summary>
/// Вид сантехники: трубы рисуются по своим соединениям (nduct_n_s…) со сдвигом слоя,
/// у машин — цветные патрубки подключений (connects.dmi: красные принимают, синие отдают).
/// </summary>
public sealed class ImperialPlumbingVisualsSystem : EntitySystem
{
    [Dependency] private readonly SpriteSystem _sprite = default!;
    [Dependency] private readonly AppearanceSystem _appearance = default!;

    private static readonly ResPath ConnectsRsi = new("/Textures/Imperial/Plumbing/connects.rsi");
    private const string PortKeyPrefix = "imperial-plumbing-port-";
    private const float Pixel = 1f / 32f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ImperialDuctComponent, ComponentStartup>((uid, comp, _) => UpdateDuct(uid, comp));
        SubscribeLocalEvent<ImperialDuctComponent, AfterAutoHandleStateEvent>((uid, comp, _) => UpdateDuct(uid, comp));
        SubscribeLocalEvent<ImperialPlumberComponent, ComponentStartup>((uid, comp, _) => UpdatePorts(uid, comp));
        SubscribeLocalEvent<ImperialPlumberComponent, AfterAutoHandleStateEvent>((uid, comp, _) => UpdatePorts(uid, comp));
        SubscribeLocalEvent<ImperialPlumberComponent, AppearanceChangeEvent>(OnAppearance);
    }

    /// <summary>duct/update_icon_state(): nduct + _n/_s/_e/_w по соединениям.</summary>
    private void UpdateDuct(EntityUid uid, ImperialDuctComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var state = "nduct";
        if ((comp.Connections & 1) != 0) state += "_n";
        if ((comp.Connections & 2) != 0) state += "_s";
        if ((comp.Connections & 4) != 0) state += "_e";
        if ((comp.Connections & 8) != 0) state += "_w";

        _sprite.LayerSetRsiState((uid, sprite), 0, state);
        var offset = ImperialPlumbing.LayerOffset(comp.Layer) * Pixel;
        _sprite.SetOffset((uid, sprite), new Vector2(offset, offset));
    }

    /// <summary>create_overlays(): патрубок на каждую сторону подключения своего слоя.</summary>
    private void UpdatePorts(EntityUid uid, ImperialPlumberComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        for (var i = 0; i < 8; i++)
        {
            if (_sprite.LayerMapTryGet((uid, sprite), PortKeyPrefix + i, out var old, false))
                _sprite.LayerSetVisible((uid, sprite), old, false);
        }

        var layer = comp.AllLayers ? 3 : comp.Layer;
        var offset = ImperialPlumbing.LayerOffset(layer) * Pixel;
        var index = 0;
        AddPorts(comp.Demand, comp.DemandColor);
        AddPorts(comp.Supply, comp.SupplyColor);

        void AddPorts(List<Direction> dirs, Color color)
        {
            foreach (var dir in dirs)
            {
                if (index >= 8)
                    return;
                var key = PortKeyPrefix + index++;
                var state = $"{DirName(dir)}-{ImperialPlumbing.LayerBit(layer)}";
                if (!_sprite.LayerMapTryGet((uid, sprite), key, out var layerIndex, false))
                {
                    layerIndex = _sprite.AddLayer((uid, sprite), new SpriteSpecifier.Rsi(ConnectsRsi, state), 0);
                    _sprite.LayerMapSet((uid, sprite), key, layerIndex);
                }
                else
                {
                    _sprite.LayerSetRsi((uid, sprite), layerIndex, ConnectsRsi, state);
                }

                _sprite.LayerSetColor((uid, sprite), layerIndex, color);
                _sprite.LayerSetOffset((uid, sprite), layerIndex, new Vector2(offset, offset));
                _sprite.LayerSetVisible((uid, sprite), layerIndex, true);
            }
        }
    }

    private static string DirName(Direction dir) => dir switch
    {
        Direction.North => "north",
        Direction.East => "east",
        Direction.West => "west",
        _ => "south",
    };

    private void OnAppearance(Entity<ImperialPlumberComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        if (_appearance.TryGetData<string>(ent, ImperialPlumbingVisuals.State, out var state, args.Component)
            && _sprite.LayerMapTryGet((ent, sprite), "base", out var baseLayer, false))
            _sprite.LayerSetRsiState((ent, sprite), baseLayer, state);

        if (_appearance.TryGetData<Color>(ent, ImperialPlumbingVisuals.OverlayColor, out var color, args.Component)
            && _sprite.LayerMapTryGet((ent, sprite), "overlay", out var overlay, false))
            _sprite.LayerSetColor((ent, sprite), overlay, color);
    }
}
