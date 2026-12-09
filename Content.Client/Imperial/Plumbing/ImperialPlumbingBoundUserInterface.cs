using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client.Imperial.UI;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Imperial.Plumbing;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client.Imperial.Plumbing;

/// <summary>Окна ChemAcclimator / ChemFilter / ChemSplitter / ChemDisposer / ChemSynthesizer / ChemReactionChamber / ChemPress TG — одно общее.</summary>
public sealed class ImperialPlumbingBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private readonly IPrototypeManager _proto = default!;

    private DefaultWindow? _window;
    private BoxContainer? _root;
    private DefaultWindow? _picker;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.SetSize = new Vector2(420, 480);
        _root = Tgui.VBox(6);
        _root.Margin = new Thickness(6);
        _window.Contents.AddChild(Tgui.Window(_root));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _picker?.Close();
    }

    private static string Format(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not ImperialPlumbingUiState plumbing || _root == null)
            return;

        _root.RemoveAllChildren();

        // Состояние и содержимое.
        var info = Tgui.LabeledList(
            (Loc.GetString("imperial-plumbing-ui-volume"), Tgui.Text($"{Format(plumbing.Volume)} / {Format(plumbing.MaxVolume)} ед.")),
            (Loc.GetString("imperial-plumbing-ui-temperature"), Tgui.Text($"{Format(plumbing.Temperature)} K")));
        if (!string.IsNullOrEmpty(plumbing.Status))
            Tgui.AddItem(info, Loc.GetString("imperial-plumbing-ui-status"), Tgui.Text(plumbing.Status, Tgui.Average));

        var contents = Tgui.VBox(2);
        foreach (var r in plumbing.Contents)
            contents.AddChild(Tgui.Text($"{Format(r.Amount)} ед. — {r.Name}", Tgui.Label));
        if (plumbing.Contents.Count == 0)
            contents.AddChild(Tgui.Text(Loc.GetString("imperial-plumbing-ui-empty"), Tgui.Label, italic: true));

        _root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-plumbing-ui-state"), null, Tgui.VBox(4, info, contents)));

        if (plumbing.Controls.Count == 0)
            return;

        var settings = Tgui.VBox(6);
        foreach (var control in plumbing.Controls)
            settings.AddChild(BuildControl(control));
        _root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-plumbing-ui-settings"), null, settings));
    }

    private Control BuildControl(ImperialPlumbingControl control)
    {
        var id = control.Id;
        switch (control.Kind)
        {
            case ImperialPlumbingControlKind.Number:
            {
                var edit = new LineEdit { Text = Format(control.Value), MinWidth = 70 };
                void Apply()
                {
                    if (float.TryParse(edit.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                        SendMessage(new ImperialPlumbingSetNumberMessage(id, Math.Clamp(v, control.Min, control.Max)));
                }
                edit.OnTextEntered += _ => Apply();
                var label = Tgui.Text(control.Label);
                label.HorizontalExpand = true;
                return Tgui.HBox(4, label,
                    Tgui.Button("−", () => SendMessage(new ImperialPlumbingSetNumberMessage(id, Math.Max(control.Min, control.Value - control.Step)))),
                    edit,
                    Tgui.Button("+", () => SendMessage(new ImperialPlumbingSetNumberMessage(id, Math.Min(control.Max, control.Value + control.Step)))),
                    Tgui.Button(Loc.GetString("imperial-plumbing-ui-apply"), Apply, Tgui.Green));
            }
            case ImperialPlumbingControlKind.Toggle:
            {
                var label = Tgui.Text(control.Label);
                label.HorizontalExpand = true;
                return Tgui.HBox(4, label, Tgui.Button(Loc.GetString(control.Enabled ? "imperial-plumbing-ui-on" : "imperial-plumbing-ui-off"),
                    () => SendMessage(new ImperialPlumbingToggleMessage(id)), control.Enabled ? Tgui.Green : Tgui.Bad, icon: "power-off"));
            }
            case ImperialPlumbingControlKind.Choice:
            {
                var options = new GridContainer { Columns = 3, HorizontalExpand = true };
                foreach (var option in control.Options)
                {
                    var optionId = option.Id;
                    var button = Tgui.Button(option.Name, () => SendMessage(new ImperialPlumbingChooseMessage(id, optionId)),
                        option.Id == control.Selected ? Tgui.Green : null, fluid: true);
                    button.HorizontalExpand = true;
                    options.AddChild(button);
                }
                return Tgui.VBox(2, Tgui.Text(control.Label, Tgui.Label), options);
            }
            case ImperialPlumbingControlKind.Text:
            {
                var edit = new LineEdit { Text = control.Text, HorizontalExpand = true };
                edit.OnTextEntered += args => SendMessage(new ImperialPlumbingTextMessage(id, args.Text));
                return Tgui.HBox(4, Tgui.Text(control.Label), edit,
                    Tgui.Button(Loc.GetString("imperial-plumbing-ui-apply"), () => SendMessage(new ImperialPlumbingTextMessage(id, edit.Text)), Tgui.Green));
            }
            default:
            {
                var list = Tgui.VBox(2);
                foreach (var entry in control.Reagents)
                {
                    var reagent = entry.Id;
                    var name = Tgui.Text(control.WithAmount ? $"{entry.Name} — {Format(entry.Amount)} ед." : entry.Name,
                        entry.Marked ? Tgui.Average : null);
                    name.HorizontalExpand = true;
                    var row = Tgui.HBox(4, name);
                    if (control.MarkLabel != null)
                        row.AddChild(Tgui.Button(control.MarkLabel, () => SendMessage(new ImperialPlumbingMarkReagentMessage(id, reagent)),
                            entry.Marked ? Tgui.Average : null));
                    row.AddChild(Tgui.Button("✕", () => SendMessage(new ImperialPlumbingRemoveReagentMessage(id, reagent)), Tgui.Bad));
                    list.AddChild(row);
                }
                if (control.Reagents.Count == 0)
                    list.AddChild(Tgui.Text(Loc.GetString("imperial-plumbing-ui-none"), Tgui.Label, italic: true));

                list.AddChild(Tgui.Button(Loc.GetString("imperial-plumbing-ui-add"), () => OpenPicker(id, control.WithAmount), Tgui.Green, icon: "plus"));
                return Tgui.VBox(2, Tgui.Text(control.Label, Tgui.Label), list);
            }
        }
    }

    /// <summary>tgui_input_list(GLOB.name2reagent): выбор реагента с поиском и, если нужно, количеством.</summary>
    private void OpenPicker(string id, bool withAmount)
    {
        _picker?.Close();
        _picker = new DefaultWindow { Title = Loc.GetString("imperial-plumbing-ui-pick"), SetSize = new Vector2(320, 420) };

        var reagents = _proto.EnumeratePrototypes<ReagentPrototype>()
            .Where(r => !r.Abstract)
            .Select(r => (r.ID, r.LocalizedName))
            .OrderBy(r => r.LocalizedName)
            .ToList();

        var search = new LineEdit { PlaceHolder = Loc.GetString("imperial-plumbing-ui-search"), HorizontalExpand = true };
        var amount = new LineEdit { Text = "10", MinWidth = 60 };
        var list = new ItemList { VerticalExpand = true, SelectMode = ItemList.ItemListSelectMode.Button };

        void Fill()
        {
            list.Clear();
            var filter = search.Text.Trim();
            foreach (var (rid, name) in reagents)
            {
                if (filter.Length > 0 && !name.Contains(filter, StringComparison.OrdinalIgnoreCase) && !rid.Contains(filter, StringComparison.OrdinalIgnoreCase))
                    continue;
                list.AddItem(name).Metadata = rid;
            }
        }

        search.OnTextChanged += _ => Fill();
        list.OnItemSelected += args =>
        {
            if (list[args.ItemIndex].Metadata is not string rid)
                return;
            float.TryParse(amount.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value);
            SendMessage(new ImperialPlumbingAddReagentMessage(id, rid, withAmount ? Math.Max(0.01f, value) : 0));
            _picker?.Close();
        };
        Fill();

        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4, Margin = new Thickness(4) };
        box.AddChild(search);
        if (withAmount)
            box.AddChild(Tgui.HBox(4, Tgui.Text(Loc.GetString("imperial-plumbing-ui-amount")), amount));
        box.AddChild(list);
        _picker.Contents.AddChild(box);
        _picker.OpenCentered();
    }
}
