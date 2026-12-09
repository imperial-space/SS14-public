using System.Numerics;
using Content.Shared.Imperial.Kitchen;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Utility;

namespace Content.Client.Imperial.Kitchen;

/// <summary>
/// Еда на противне и тарелках видна поверх посуды: каждое блюдо внутри рисуется уменьшенной копией своего спрайта.
/// </summary>
public sealed class ImperialTrayContentsVisualsSystem : EntitySystem
{
    [Dependency] private readonly SpriteSystem _sprite = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;

    private const string StorageContainer = "storagebase";
    private const string LayerPrefix = "imperial_tray_food_";
    private const int MaxShown = 6;
    private const float ItemScale = 0.55f;

    private static readonly Vector2[] OneSlot = [new(0f, 0.03f)];
    private static readonly Vector2[] TwoSlots = [new(-0.12f, 0.03f), new(0.12f, 0.03f)];
    private static readonly Vector2[] GridSlots =
    [
        new(-0.2f, 0.08f), new(0f, 0.08f), new(0.2f, 0.08f),
        new(-0.2f, -0.1f), new(0f, -0.1f), new(0.2f, -0.1f),
    ];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialOvenTrayComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ImperialOvenTrayComponent, EntInsertedIntoContainerMessage>(OnContentsChanged);
        SubscribeLocalEvent<ImperialOvenTrayComponent, EntRemovedFromContainerMessage>(OnContentsChanged);
    }

    private void OnStartup(Entity<ImperialOvenTrayComponent> ent, ref ComponentStartup args)
    {
        Refresh(ent);
    }

    private void OnContentsChanged<T>(Entity<ImperialOvenTrayComponent> ent, ref T args) where T : ContainerModifiedMessage
    {
        if (args.Container.ID == StorageContainer)
            Refresh(ent);
    }

    private void Refresh(Entity<ImperialOvenTrayComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var tray = (ent.Owner, sprite);
        for (var i = 0; i < MaxShown; i++)
        {
            if (_sprite.LayerMapTryGet(tray, LayerPrefix + i, out _, false))
                _sprite.RemoveLayer(tray, LayerPrefix + i);
        }

        if (!_container.TryGetContainer(ent, StorageContainer, out var container))
            return;

        var count = Math.Min(container.ContainedEntities.Count, MaxShown);
        var slots = count switch
        {
            1 => OneSlot,
            2 => TwoSlots,
            _ => GridSlots,
        };

        for (var i = 0; i < count; i++)
        {
            var item = container.ContainedEntities[i];
            if (!TryComp<SpriteComponent>(item, out var itemSprite))
                continue;

            foreach (var layer in itemSprite.AllLayers)
            {
                var rsi = layer.Rsi ?? itemSprite.BaseRSI;
                if (!layer.Visible || rsi == null || layer.RsiState.Name is not { } state)
                    continue;

                var index = _sprite.AddLayer(tray, new SpriteSpecifier.Rsi(rsi.Path, state));
                _sprite.LayerMapSet(tray, LayerPrefix + i, index);
                _sprite.LayerSetScale(tray, index, new Vector2(ItemScale, ItemScale));
                _sprite.LayerSetOffset(tray, index, slots[i]);
                _sprite.LayerSetColor(tray, index, layer.Color);
                break;
            }
        }
    }
}
