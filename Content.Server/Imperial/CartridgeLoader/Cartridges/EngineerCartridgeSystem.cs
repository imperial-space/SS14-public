using Content.Shared.Atmos.Components;
using Content.Shared.CartridgeLoader;
using Content.Server.CartridgeLoader;

namespace Content.Server.Imperial.CartridgeLoader.Cartridges;

public sealed class EngineerCartridgeSystem : EntitySystem
{
    [Dependency] private readonly CartridgeLoaderSystem _cartridgeLoaderSystem = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EngineerCartridgeComponent, CartridgeAddedEvent>(OnCartridgeAdded);
        SubscribeLocalEvent<EngineerCartridgeComponent, CartridgeRemovedEvent>(OnCartridgeRemoved);
    }

    private void OnCartridgeAdded(Entity<EngineerCartridgeComponent> ent, ref CartridgeAddedEvent args)
    {
        var gasAnalyzer = EnsureComp<GasAnalyzerComponent>(args.Loader);
        _cartridgeLoaderSystem.ActivateProgram(args.Loader, ent.Owner);
    }

    private void OnCartridgeRemoved(Entity<EngineerCartridgeComponent> ent, ref CartridgeRemovedEvent args)
    {
        // only remove when the program itself is removed
        if (!_cartridgeLoaderSystem.HasProgram<EngineerCartridgeComponent>(args.Loader))
        {
            RemComp<GasAnalyzerComponent>(args.Loader);
        }
    }
}
