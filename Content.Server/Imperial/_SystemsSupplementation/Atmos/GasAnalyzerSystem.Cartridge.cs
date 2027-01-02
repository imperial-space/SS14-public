using Content.Server.CartridgeLoader;
using Content.Server.Imperial.CartridgeLoader.Cartridges;
using Content.Shared.Atmos.Components;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class GasAnalyzerSystem
{
    private partial void OnAfterInteractCartridge(Entity<EngineerCartridgeComponent> entity, ref CartridgeAfterInteractEvent args)
    {
        var target = args.InteractEvent.Target;
        var loader = args.Loader;
        if (target != null && !_interactionSystem.InRangeUnobstructed((args.InteractEvent.User, null), (target.Value, null)))
        {
            target = null; // if the target is out of reach, invalidate it
        }
        if (TryComp<GasAnalyzerComponent>(loader, out var analyzerComponent))
        {
            ActivateAnalyzer((loader, analyzerComponent), args.InteractEvent.User, target);
            args.InteractEvent.Handled = true;
        }
    }
}
