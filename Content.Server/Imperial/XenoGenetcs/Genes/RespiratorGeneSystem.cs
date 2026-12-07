using Content.Shared.Imperial.XenoGenetics;
using Robust.Shared.Prototypes;
using System.Linq;
using Content.Shared.Imperial.XenoGenetics.Genes.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Imperial.XenoGenetics.Components;
using Content.Server.Body.Components;
using Content.Shared.Zombies;

namespace Content.Server.Imperial.XenoGenetics.Genes;

public sealed class RespiratorGeneSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RespiratorGeneComponent, GeneInsertedEvent>(OnGeneInsert);
        SubscribeLocalEvent<RespiratorGeneComponent, GeneWithdrawnEvent>(OnGeneWithdraw);
    }
    private void OnGeneInsert(EntityUid uid, RespiratorGeneComponent component, ref GeneInsertedEvent args)
    {
        if (!TryComp<RespiratorComponent>(args.Target, out var respirator))
            return;

        var gene = EnsureComp<XenoGeneComponent>(args.Gene);
        if (gene.GeneMultiplier * 100f >= component.GeneNeeded)
        {
            RemComp<RespiratorComponent>(args.Target);
            component.Active = true;
        }
    }
    private void OnGeneWithdraw(EntityUid uid, RespiratorGeneComponent component, ref GeneWithdrawnEvent args)
    {
        if (!component.Active)
            return;

        component.Active = false;

        if (HasComp<RespiratorComponent>(args.Target))
            return;

        if (HasComp<ZombieComponent>(args.Target))
            return;

        var name = Factory.GetComponentName<RespiratorComponent>();
        if (Prototype(args.Target) is not { } prototype || !prototype.Components.TryGetValue(name, out var entry))
        {
            Log.Warning("Cannot restore {Component} on {Entity} (proto: {Proto}) after gene withdrawal", name, ToPrettyString(args.Target), Prototype(args.Target)?.ID ?? "unknown");
            return;
        }

        EntityManager.AddComponent(args.Target, entry);
    }
}
