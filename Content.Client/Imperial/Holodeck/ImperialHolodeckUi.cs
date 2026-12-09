using System.Numerics;
using Content.Client.Imperial.UI;
using Content.Shared.Imperial.Holodeck;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client.Imperial.Holodeck;

/// <summary>Holodeck.jsx TG: обычные программы, опасные — только без защиты, кнопка защиты для силиконов.</summary>
public sealed class ImperialHolodeckBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DefaultWindow? _window;
    private BoxContainer? _root;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.SetSize = new Vector2(400, 500);
        _root = Tgui.VBox(6);
        _root.Margin = new Thickness(6);
        _window.Contents.AddChild(Tgui.Window(_root));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not ImperialHolodeckBuiState holo || _root == null)
            return;
        _root.RemoveAllChildren();

        if (!holo.Linked)
            _root.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-holodeck-no-room"), Tgui.Bad));

        var safety = Tgui.Button(Loc.GetString("imperial-holodeck-safeties"), () => SendMessage(new ImperialHolodeckSafetyMessage()),
            holo.SafetyOff ? Tgui.Bad : Tgui.Green, disabled: !holo.CanToggleSafety, icon: holo.SafetyOff ? "unlock" : "lock");

        var normal = Tgui.VBox(2);
        var dangerous = Tgui.VBox(2);
        foreach (var program in holo.Programs)
        {
            var id = program.Id;
            var button = Tgui.Button(program.Name, () => SendMessage(new ImperialHolodeckLoadMessage(id)),
                program.Id == holo.Program ? Tgui.Green : program.Restricted ? Tgui.Bad : null, fluid: true);
            (program.Restricted ? dangerous : normal).AddChild(button);
        }
        _root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-holodeck-default-programs"), safety, normal));
        if (holo.SafetyOff)
            _root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-holodeck-dangerous-programs"), null, dangerous));
    }
}
