using Content.Client.Eui;
using Content.Shared.Eui;
using Content.Shared.Imperial.CentCom.UI;
using JetBrains.Annotations;

namespace Content.Client.Imperial.CentCom.UI;

[UsedImplicitly]
public sealed class CentComTemplatesEui : BaseEui
{
    private readonly CentComTemplatesWindow _window = new();

    public CentComTemplatesEui()
    {
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnMessage += SendMessage;
    }

    public override void Opened()
    {
        _window.OpenCentered();
        SendMessage(new CentComTemplatesEuiMsg.RequestTargets());
    }

    public override void Closed()
    {
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is CentComTemplatesEuiState templates)
            _window.UpdateTemplates(templates);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        switch (msg)
        {
            case CentComTemplatesEuiMsg.Targets targets:
                _window.SendTab.UpdateTargets(targets.Stations, targets.Faxes);
                break;
            case CentComTemplatesEuiMsg.Saved saved:
                _window.FinishEditing(saved.Id);
                break;
            case CentComTemplatesEuiMsg.Status status:
                _window.ShowStatus(status.Text, status.Error);
                break;
        }
    }
}
