using System.Linq;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Server.Imperial.CentCom.Systems;
using Content.Shared.Administration;
using Content.Shared.Eui;
using Content.Shared.Imperial.CentCom.Types;
using Content.Shared.Imperial.CentCom.UI;

namespace Content.Server.Imperial.CentCom.UI;

/// <summary>Окно шаблонов ЦК у администратора: список, правка и отправка.</summary>
public sealed class CentComTemplatesEui : BaseEui
{
    [Dependency] private readonly IAdminManager _admin = default!;
    [Dependency] private readonly IEntityManager _entity = default!;

    private readonly CentComTemplateSystem _templates;
    private readonly CentComTemplateKind _startKind;

    public CentComTemplatesEui(CentComTemplateKind startKind)
    {
        IoCManager.InjectDependencies(this);
        _templates = _entity.System<CentComTemplateSystem>();
        _startKind = startKind;
    }

    public override void Opened()
    {
        base.Opened();
        _templates.TemplatesChanged += StateDirty;
        StateDirty();
    }

    public override void Closed()
    {
        base.Closed();
        _templates.TemplatesChanged -= StateDirty;
    }

    public override EuiStateBase GetNewState()
    {
        return new CentComTemplatesEuiState
        {
            StartKind = _startKind,
            Templates = _templates.GetTemplates().ToList(),
        };
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (IsShutDown)
            return;

        if (!_admin.HasAdminFlag(Player, AdminFlags.Admin))
        {
            Close();
            return;
        }

        switch (msg)
        {
            case CentComTemplatesEuiMsg.RequestTargets:
            {
                SendMessage(new CentComTemplatesEuiMsg.Targets
                {
                    Stations = _templates.GetStationEntries(),
                    Faxes = _templates.GetFaxEntries(),
                });
                break;
            }
            case CentComTemplatesEuiMsg.Save save:
            {
                if (!_templates.TrySave(save.Template, Player, out var id, out var error))
                {
                    SendStatus(error, true);
                    break;
                }

                SendMessage(new CentComTemplatesEuiMsg.Saved { Id = id });
                SendStatus(Loc.GetString("centcom-templates-status-saved"));
                break;
            }
            case CentComTemplatesEuiMsg.Delete delete:
            {
                var deleted = _templates.TryDelete(delete.Id, Player, out var error);
                SendStatus(error ?? Loc.GetString("centcom-templates-status-deleted"), !deleted);
                break;
            }
            case CentComTemplatesEuiMsg.Send send:
            {
                var sent = _templates.TrySend(send.Template, _entity.GetEntity(send.Station), _entity.GetEntity(send.Fax),
                    send.Values, Player, out var error);
                SendStatus(error ?? Loc.GetString("centcom-templates-status-sent"), !sent);
                break;
            }
        }
    }

    private void SendStatus(string text, bool error = false)
    {
        SendMessage(new CentComTemplatesEuiMsg.Status { Text = text, Error = error });
    }
}
