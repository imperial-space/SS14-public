using System.Linq;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Imperial.Plumbing;
using Robust.Server.GameObjects;

namespace Content.Server.Imperial.Plumbing;

/// <summary>Общее окно сантехники: состояние машины и её настройки, как ChemAcclimator/ChemFilter/ChemSplitter… в tgui.</summary>
public sealed partial class ImperialPlumbingSystem
{
    [Dependency] private readonly UserInterfaceSystem _ui = default!;

    private const int MaxProductName = 32;

    private void InitializeUi()
    {
        SubscribeLocalEvent<ImperialPlumberComponent, BoundUIOpenedEvent>((ent, ref args) => UpdateUi(ent));
        SubscribeLocalEvent<ImperialPlumberComponent, ImperialPlumbingSetNumberMessage>(OnSetNumber);
        SubscribeLocalEvent<ImperialPlumberComponent, ImperialPlumbingToggleMessage>(OnToggle);
        SubscribeLocalEvent<ImperialPlumberComponent, ImperialPlumbingChooseMessage>(OnChoose);
        SubscribeLocalEvent<ImperialPlumberComponent, ImperialPlumbingAddReagentMessage>(OnAddReagent);
        SubscribeLocalEvent<ImperialPlumberComponent, ImperialPlumbingRemoveReagentMessage>(OnRemoveReagent);
        SubscribeLocalEvent<ImperialPlumberComponent, ImperialPlumbingMarkReagentMessage>(OnMarkReagent);
        SubscribeLocalEvent<ImperialPlumberComponent, ImperialPlumbingTextMessage>(OnText);
    }

    private string ReagentName(string id)
    {
        return _proto.TryIndex<ReagentPrototype>(id, out var proto) ? proto.LocalizedName : id;
    }

    private static ImperialPlumbingControl Number(string id, string label, float value, float min, float max, float step = 1)
    {
        return new ImperialPlumbingControl { Id = id, Label = label, Kind = ImperialPlumbingControlKind.Number, Value = value, Min = min, Max = max, Step = step };
    }

    private static ImperialPlumbingControl Toggle(string id, string label, bool value)
    {
        return new ImperialPlumbingControl { Id = id, Label = label, Kind = ImperialPlumbingControlKind.Toggle, Enabled = value };
    }

    private ImperialPlumbingControl ReagentList(string id, string label, IEnumerable<(string Id, float Amount, bool Marked)> entries, bool withAmount, string? mark = null)
    {
        return new ImperialPlumbingControl
        {
            Id = id,
            Label = label,
            Kind = ImperialPlumbingControlKind.Reagents,
            WithAmount = withAmount,
            MarkLabel = mark,
            Reagents = entries.Select(e => new ImperialPlumbingReagentEntry { Id = e.Id, Name = ReagentName(e.Id), Amount = e.Amount, Marked = e.Marked }).ToList(),
        };
    }

    public void UpdateUi(Entity<ImperialPlumberComponent> ent)
    {
        if (!_ui.HasUi(ent, ImperialPlumbingUiKey.Key))
            return;

        var controls = new List<ImperialPlumbingControl>();
        var status = string.Empty;
        var uid = ent.Owner;

        if (TryComp<ImperialPlumbingAcclimatorComponent>(uid, out var acclimator))
        {
            status = Loc.GetString($"imperial-plumbing-acclimator-{acclimator.State.ToString().ToLowerInvariant()}");
            controls.Add(Number("target", Loc.GetString("imperial-plumbing-target-temperature"), acclimator.TargetTemperature, 1, 1000));
            controls.Add(Number("volume", Loc.GetString("imperial-plumbing-acclimator-volume"), acclimator.MaxVolume, 1, 200));
        }
        else if (TryComp<ImperialPlumbingFilterComponent>(uid, out var filter))
        {
            controls.Add(ReagentList("left", Loc.GetString("imperial-plumbing-filter-left"), filter.Left.Select(r => (r, 0f, false)), false));
            controls.Add(ReagentList("right", Loc.GetString("imperial-plumbing-filter-right"), filter.Right.Select(r => (r, 0f, false)), false));
        }
        else if (TryComp<ImperialPlumbingSplitterComponent>(uid, out var splitter))
        {
            controls.Add(Number("straight", Loc.GetString("imperial-plumbing-splitter-straight"), splitter.Straight, 1, ImperialPlumbingSplitterComponent.MaxTransfer));
            controls.Add(Number("left", Loc.GetString("imperial-plumbing-splitter-left"), splitter.Left, 1, ImperialPlumbingSplitterComponent.MaxTransfer));
            controls.Add(Number("right", Loc.GetString("imperial-plumbing-splitter-right"), splitter.Right, 1, ImperialPlumbingSplitterComponent.MaxTransfer));
        }
        else if (TryComp<ImperialPlumbingDisposerComponent>(uid, out var disposer))
        {
            controls.Add(Toggle("on", Loc.GetString("imperial-plumbing-power"), disposer.On));
            controls.Add(Number("rate", Loc.GetString("imperial-plumbing-disposer-rate"), disposer.Rate, 0.1f, ImperialPlumbingDisposerComponent.MaxRate, 0.5f));
        }
        else if (TryComp<ImperialPlumbingSynthesizerComponent>(uid, out var synth))
        {
            controls.Add(new ImperialPlumbingControl
            {
                Id = "amount",
                Label = Loc.GetString("imperial-plumbing-synth-amount"),
                Kind = ImperialPlumbingControlKind.Choice,
                Selected = synth.Amount.ToString(),
                Options = Enumerable.Range(0, 6).Select(i => new ImperialPlumbingOption { Id = i.ToString(), Name = i.ToString() }).ToList(),
            });
            controls.Add(new ImperialPlumbingControl
            {
                Id = "reagent",
                Label = Loc.GetString("imperial-plumbing-synth-reagent"),
                Kind = ImperialPlumbingControlKind.Choice,
                Selected = synth.Reagent ?? string.Empty,
                Options = synth.Reagents.Where(r => _proto.HasIndex<ReagentPrototype>(r))
                    .Select(r => new ImperialPlumbingOption { Id = r, Name = ReagentName(r) }).OrderBy(o => o.Name).ToList(),
            });
        }
        else if (TryComp<ImperialPlumbingReactionChamberComponent>(uid, out var chamber))
        {
            status = Loc.GetString(chamber.Emptying ? "imperial-plumbing-chamber-emptying" : "imperial-plumbing-chamber-filling");
            controls.Add(Number("target", Loc.GetString("imperial-plumbing-target-temperature"), chamber.TargetTemperature, 0, 1000));
            controls.Add(ReagentList("required", Loc.GetString("imperial-plumbing-chamber-required"),
                chamber.Required.Select(kv => (kv.Key, kv.Value, false)).Concat(chamber.Catalysts.Select(kv => (kv.Key, kv.Value, true))),
                true, Loc.GetString("imperial-plumbing-chamber-catalyst")));
        }
        else if (TryComp<ImperialPlumbingPillPressComponent>(uid, out var press))
        {
            var max = press.Product == "pill" ? 20 : 30;
            controls.Add(new ImperialPlumbingControl
            {
                Id = "product",
                Label = Loc.GetString("imperial-plumbing-press-product"),
                Kind = ImperialPlumbingControlKind.Choice,
                Selected = press.Product,
                Options = new()
                {
                    new ImperialPlumbingOption { Id = "pill", Name = Loc.GetString("imperial-plumbing-press-pill") },
                    new ImperialPlumbingOption { Id = "bottle", Name = Loc.GetString("imperial-plumbing-press-bottle") },
                },
            });
            controls.Add(Number("volume", Loc.GetString("imperial-plumbing-press-volume"), press.Volume, ImperialPlumbingPillPressComponent.MinVolume, max));
            if (press.Product == "pill")
                controls.Add(Number("pilltype", Loc.GetString("imperial-plumbing-press-pilltype"), press.PillType + 1, 1, SharedChemMaster.PillTypes));
            controls.Add(new ImperialPlumbingControl { Id = "name", Label = Loc.GetString("imperial-plumbing-press-name"), Kind = ImperialPlumbingControlKind.Text, Text = press.ProductName });
        }
        else if (TryComp<ImperialPlumbingBottlerComponent>(uid, out var bottler))
        {
            controls.Add(Number("amount", Loc.GetString("imperial-plumbing-bottler-amount"), bottler.Amount, 1, 100));
        }
        else if (TryComp<ImperialPlumbingGrinderComponent>(uid, out var grinder))
        {
            controls.Add(new ImperialPlumbingControl
            {
                Id = "mode",
                Label = Loc.GetString("imperial-plumbing-grinder-mode"),
                Kind = ImperialPlumbingControlKind.Choice,
                Selected = grinder.Juice ? "juice" : "grind",
                Options = new()
                {
                    new ImperialPlumbingOption { Id = "grind", Name = Loc.GetString("imperial-plumbing-grinder-grind") },
                    new ImperialPlumbingOption { Id = "juice", Name = Loc.GetString("imperial-plumbing-grinder-juice") },
                },
            });
        }
        else if (TryComp<ImperialPlumbingBufferComponent>(uid, out var buffer))
        {
            status = Loc.GetString($"imperial-plumbing-buffer-{buffer.Mode.ToString().ToLowerInvariant()}");
            controls.Add(Number("activation", Loc.GetString("imperial-plumbing-buffer-activation"), buffer.ActivationVolume, 1, 200));
        }
        else if (TryComp<ImperialPlumbingSenderComponent>(uid, out var sender))
        {
            status = Loc.GetString(sender.Target is { } target && !Deleted(target) ? "imperial-plumbing-sender-linked" : "imperial-plumbing-sender-unlinked");
        }

        var contents = new List<ImperialPlumbingReagentEntry>();
        float volume = 0, maxVolume = 0, temperature = 0;
        if (TryGetSolution(uid, ent.Comp, out _, out var solution))
        {
            volume = solution.Volume.Float();
            maxVolume = solution.MaxVolume.Float();
            temperature = solution.Temperature;
            foreach (var r in solution.Contents)
                contents.Add(new ImperialPlumbingReagentEntry { Id = r.Reagent.Prototype, Name = ReagentName(r.Reagent.Prototype), Amount = r.Quantity.Float() });
        }

        _ui.SetUiState(uid, ImperialPlumbingUiKey.Key, new ImperialPlumbingUiState(status, contents, volume, maxVolume, temperature, controls));
    }

    private void OnSetNumber(Entity<ImperialPlumberComponent> ent, ref ImperialPlumbingSetNumberMessage args)
    {
        var uid = ent.Owner;
        var v = args.Value;
        if (float.IsNaN(v) || float.IsInfinity(v))
            return;

        if (TryComp<ImperialPlumbingAcclimatorComponent>(uid, out var acclimator))
        {
            if (args.Id == "target")
                acclimator.TargetTemperature = Math.Clamp(v, 1, 1000);
            else if (args.Id == "volume" && TryGetSolution(uid, ent.Comp, out _, out var sol))
                acclimator.MaxVolume = Math.Clamp(v, 1, sol.MaxVolume.Float());
        }
        else if (TryComp<ImperialPlumbingSplitterComponent>(uid, out var splitter))
        {
            var value = Math.Clamp((int) v, 1, ImperialPlumbingSplitterComponent.MaxTransfer);
            switch (args.Id)
            {
                case "straight": splitter.Straight = value; break;
                case "left": splitter.Left = value; break;
                case "right": splitter.Right = value; break;
            }
        }
        else if (TryComp<ImperialPlumbingDisposerComponent>(uid, out var disposer) && args.Id == "rate")
        {
            disposer.Rate = MathF.Round(Math.Clamp(v, 0.1f, ImperialPlumbingDisposerComponent.MaxRate), 2);
        }
        else if (TryComp<ImperialPlumbingReactionChamberComponent>(uid, out var chamber) && args.Id == "target")
        {
            chamber.TargetTemperature = Math.Clamp(v, 0, 1000);
        }
        else if (TryComp<ImperialPlumbingPillPressComponent>(uid, out var press))
        {
            if (args.Id == "volume")
                press.Volume = Math.Clamp(v, ImperialPlumbingPillPressComponent.MinVolume, press.Product == "pill" ? 20 : 30);
            else if (args.Id == "pilltype")
                press.PillType = (uint) Math.Clamp((int) v - 1, 0, (int) SharedChemMaster.PillTypes - 1);
        }
        else if (TryComp<ImperialPlumbingBottlerComponent>(uid, out var bottler) && args.Id == "amount")
        {
            bottler.Amount = Math.Clamp(MathF.Round(v), 1, 100);
        }
        else if (TryComp<ImperialPlumbingBufferComponent>(uid, out var buffer) && args.Id == "activation")
        {
            buffer.ActivationVolume = Math.Clamp(v, 1, 200);
        }

        UpdateUi(ent);
    }

    private void OnToggle(Entity<ImperialPlumberComponent> ent, ref ImperialPlumbingToggleMessage args)
    {
        if (TryComp<ImperialPlumbingDisposerComponent>(ent, out var disposer) && args.Id == "on")
            disposer.On = !disposer.On;
        UpdateUi(ent);
    }

    private void OnChoose(Entity<ImperialPlumberComponent> ent, ref ImperialPlumbingChooseMessage args)
    {
        var uid = ent.Owner;
        if (TryComp<ImperialPlumbingSynthesizerComponent>(uid, out var synth))
        {
            if (args.Id == "amount" && int.TryParse(args.Option, out var amount) && amount is >= 0 and <= 5)
                synth.Amount = amount;
            else if (args.Id == "reagent" && synth.Reagents.Contains(args.Option))
            {
                synth.Reagent = args.Option;
                // Смена реагента сливает бак, как reagents.clear_reagents() у TG.
                if (TryGetSolution(uid, ent.Comp, out var soln, out _))
                    _solution.RemoveAllSolution(soln);
            }
        }
        else if (TryComp<ImperialPlumbingPillPressComponent>(uid, out var press) && args.Id == "product" && args.Option is "pill" or "bottle")
        {
            press.Product = args.Option;
            press.Volume = Math.Min(press.Volume, press.Product == "pill" ? 20 : 30);
        }
        else if (TryComp<ImperialPlumbingGrinderComponent>(uid, out var grinder) && args.Id == "mode")
        {
            grinder.Juice = args.Option == "juice";
        }

        UpdateUi(ent);
    }

    private void OnAddReagent(Entity<ImperialPlumberComponent> ent, ref ImperialPlumbingAddReagentMessage args)
    {
        if (!_proto.HasIndex<ReagentPrototype>(args.Reagent))
            return;

        var uid = ent.Owner;
        if (TryComp<ImperialPlumbingFilterComponent>(uid, out var filter))
        {
            var list = args.Id == "left" ? filter.Left : args.Id == "right" ? filter.Right : null;
            if (list != null && !list.Contains(args.Reagent))
                list.Add(args.Reagent);
        }
        else if (TryComp<ImperialPlumbingReactionChamberComponent>(uid, out var chamber) && args.Id == "required")
        {
            var amount = MathF.Round(Math.Clamp(args.Amount, 0.01f, 200f), 2);
            if (!chamber.Catalysts.ContainsKey(args.Reagent))
                chamber.Required[args.Reagent] = amount;
        }

        UpdateUi(ent);
    }

    private void OnRemoveReagent(Entity<ImperialPlumberComponent> ent, ref ImperialPlumbingRemoveReagentMessage args)
    {
        var uid = ent.Owner;
        if (TryComp<ImperialPlumbingFilterComponent>(uid, out var filter))
        {
            if (args.Id == "left")
                filter.Left.Remove(args.Reagent);
            else if (args.Id == "right")
                filter.Right.Remove(args.Reagent);
        }
        else if (TryComp<ImperialPlumbingReactionChamberComponent>(uid, out var chamber))
        {
            chamber.Required.Remove(args.Reagent);
            chamber.Catalysts.Remove(args.Reagent);
        }

        UpdateUi(ent);
    }

    /// <summary>catalyst / catremove: реагент становится катализатором и обратно.</summary>
    private void OnMarkReagent(Entity<ImperialPlumberComponent> ent, ref ImperialPlumbingMarkReagentMessage args)
    {
        if (TryComp<ImperialPlumbingReactionChamberComponent>(ent, out var chamber))
        {
            if (chamber.Required.Remove(args.Reagent, out var amount))
                chamber.Catalysts[args.Reagent] = amount;
            else if (chamber.Catalysts.Remove(args.Reagent, out amount))
                chamber.Required[args.Reagent] = amount;
        }

        UpdateUi(ent);
    }

    private void OnText(Entity<ImperialPlumberComponent> ent, ref ImperialPlumbingTextMessage args)
    {
        if (TryComp<ImperialPlumbingPillPressComponent>(ent, out var press) && args.Id == "name")
        {
            var text = args.Text.Trim();
            if (text.Length > MaxProductName)
                text = text[..MaxProductName];
            if (text.Length > 0)
                press.ProductName = text;
        }

        UpdateUi(ent);
    }
}
