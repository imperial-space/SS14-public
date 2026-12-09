using System.Linq;
using Content.Client.Imperial.UI;
using Content.Client.UserInterface.Fragments;
using Content.Shared.CartridgeLoader;
using Content.Shared.Imperial.Newscaster;
using Content.Shared.Imperial.Ntos;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client.Imperial.Ntos;

/// <summary>Общая основа программ NtOS: прокручиваемый экран в стиле tgui.</summary>
public abstract partial class ImperialNtosFragment : UIFragment
{
    protected BoxContainer Root = default!;
    private Control _control = default!;
    protected BoundUserInterface Ui = default!;

    public override Control GetUIFragmentRoot() => _control;

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        Ui = userInterface;
        Root = Tgui.VBox(6);
        Root.Margin = new Thickness(6);
        _control = Tgui.Window(Root);
    }

    protected void Send(CartridgeMessageEvent message) => Ui.SendMessage(new CartridgeUiMessage(message));
}

/// <summary>NTNet Software Download Tool.</summary>
public sealed partial class ImperialNtosDownloaderUi : ImperialNtosFragment
{
    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not ImperialNtosDownloaderUiState downloader)
            return;
        Root.RemoveAllChildren();
        Root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-ntos-downloader-disk"), null,
            Tgui.ProgressBar(downloader.Total > 0 ? 1f - downloader.Free / (float) downloader.Total : 0, Tgui.Blue,
                Loc.GetString("imperial-ntos-downloader-free", ("free", downloader.Free), ("total", downloader.Total)))));
        foreach (var group in downloader.Programs.GroupBy(p => p.Category))
        {
            var list = Tgui.VBox(4);
            foreach (var program in group)
            {
                var id = program.Id;
                // Название, размер и кнопка — одной строкой; описание переносится ниже на всю ширину,
                // иначе длинный текст выталкивает кнопку за край окна.
                var row = Tgui.HBox(6);
                var name = Tgui.Text(program.Name, bold: true);
                name.HorizontalExpand = true;
                name.ClipText = true;
                row.AddChild(name);
                row.AddChild(Tgui.Text(Loc.GetString("imperial-ntos-downloader-size", ("size", program.Size)), Tgui.Label));
                row.AddChild(program.Installed
                    ? Tgui.Button(Loc.GetString("imperial-ntos-downloader-installed"), disabled: true, icon: "check")
                    : Tgui.Button(Loc.GetString(program.Allowed ? "imperial-ntos-downloader-download" : "imperial-ntos-downloader-denied"),
                        () => Send(new ImperialNtosDownloadMessage(id)), program.Allowed ? Tgui.Green : Tgui.Bad,
                        disabled: !program.Allowed || program.Size > downloader.Free, icon: "download"));
                var entry = Tgui.VBox(0);
                entry.AddChild(row);
                entry.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(program.Description), Tgui.Label));
                list.AddChild(entry);
            }
            Root.AddChild(Tgui.MakeSection(Loc.GetString($"imperial-ntos-category-{group.Key.ToLowerInvariant()}"), null, list));
        }
    }
}

/// <summary>NtosNewscaster: каналы, статьи и публикация.</summary>
public sealed partial class ImperialNtosNewsUi : ImperialNtosFragment
{
    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not ImperialNtosNewsUiState news)
            return;
        Root.RemoveAllChildren();
        if (news.Wanted is { Active: true } wanted)
            Root.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-ntos-news-wanted", ("criminal", wanted.Criminal), ("crime", wanted.Crime)), Tgui.Bad));

        var channels = Tgui.VBox(2);
        foreach (var channel in news.Channels)
        {
            var id = channel.Id;
            channels.AddChild(Tgui.Button(channel.Name, () => Send(new ImperialNtosNewsViewMessage(id)),
                news.Viewing == id ? Tgui.Primary : channel.Censored ? Tgui.Bad : Tgui.Section, fluid: true));
        }
        Root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-newscaster-channels"), null, channels));

        if (news.Channels.FirstOrDefault(c => c.Id == news.Viewing) is not { } viewing)
            return;
        var body = Tgui.VBox(6);
        if (viewing.Censored)
        {
            body.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-newscaster-dnotice"), Tgui.Bad));
        }
        else
        {
            body.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(viewing.Description), Tgui.Label));
            foreach (var message in viewing.Messages)
            {
                body.AddChild(Tgui.Text(message.CensoredAuthor
                    ? Loc.GetString("imperial-newscaster-by-redacted")
                    : Loc.GetString("imperial-newscaster-by", ("author", message.Author), ("time", message.Time)), Tgui.Label, italic: true));
                body.AddChild(Tgui.Paragraph(message.CensoredBody
                    ? Loc.GetString("imperial-newscaster-story-censored")
                    : FormattedMessage.EscapeText(message.Body)));
            }
            if (!viewing.Locked || viewing.Author == news.User)
            {
                var text = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("imperial-newscaster-story-prompt") };
                var id = viewing.Id;
                body.AddChild(Tgui.HBox(4, text, Tgui.Button(Loc.GetString("imperial-newscaster-submit-story"), () =>
                {
                    Send(new ImperialNtosNewsPostMessage(id, text.Text));
                    text.Text = string.Empty;
                }, Tgui.Green, icon: "print")));
            }
        }
        Root.AddChild(Tgui.MakeSection(viewing.Name, null, body));
    }
}

/// <summary>Доска заказов в КПК.</summary>
public sealed partial class ImperialNtosBountyUi : ImperialNtosFragment
{
    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not ImperialNtosBountyUiState bounty)
            return;
        Root.RemoveAllChildren();
        foreach (var request in bounty.Requests)
        {
            var reqId = request.AccountId;
            var mine = bounty.HasAccount && request.AccountId == bounty.AccountId;
            var content = Tgui.VBox(4);
            content.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(request.Description)));
            foreach (var applicant in request.Applicants)
            {
                var appId = applicant.AccountId;
                var row = Tgui.HBox(4, Tgui.Text(applicant.Name));
                if (mine)
                    row.AddChild(Tgui.Button(Loc.GetString("imperial-newscaster-bounty-pay"),
                        () => Send(new ImperialNtosBountyMessage(ImperialNewscasterBountyAction.Pay, reqId, appId)), Tgui.Green));
                content.AddChild(row);
            }
            var button = mine
                ? Tgui.Button(Loc.GetString("imperial-newscaster-bounty-delete"), () => Send(new ImperialNtosBountyMessage(ImperialNewscasterBountyAction.Delete, reqId)), Tgui.Bad)
                : Tgui.Button(Loc.GetString("imperial-newscaster-bounty-apply"), () => Send(new ImperialNtosBountyMessage(ImperialNewscasterBountyAction.Apply, reqId)), disabled: !bounty.HasAccount);
            Root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-newscaster-bounty-title", ("owner", request.Owner), ("value", request.Value)), button, content));
        }
        if (bounty.Requests.Count == 0)
            Root.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-bounty-none"), Tgui.Label, italic: true));

        var text = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("imperial-newscaster-bounty-text") };
        var value = new LineEdit { MinWidth = 60, Text = "1" };
        Root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-newscaster-bounty-new"), null, Tgui.HBox(4, text, value,
            Tgui.Button(Loc.GetString("imperial-newscaster-bounty-create"), () =>
            {
                int.TryParse(value.Text, out var amount);
                Send(new ImperialNtosBountyMessage(ImperialNewscasterBountyAction.Create, value: amount, text: text.Text));
            }, Tgui.Green, disabled: !bounty.HasAccount))));
    }
}

/// <summary>AtmoZphere: давление, температура и состав воздуха вокруг.</summary>
public sealed partial class ImperialNtosAtmosUi : ImperialNtosFragment
{
    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not ImperialNtosAtmosUiState atmos)
            return;
        Root.RemoveAllChildren();
        var list = Tgui.LabeledList(
            (Loc.GetString("imperial-ntos-atmos-pressure"), Tgui.Text($"{atmos.Pressure:0.##} кПа")),
            (Loc.GetString("imperial-ntos-atmos-temperature"), Tgui.Text($"{atmos.Temperature:0.#} K ({atmos.Temperature - 273.15f:0.#} °C)")));
        foreach (var gas in atmos.Gases.OrderByDescending(g => g.Moles))
            Tgui.AddItem(list, gas.Gas, Tgui.Text($"{gas.Percent:0.##}% ({gas.Moles:0.##} моль)"));
        Root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-ntos-atmos-title"),
            Tgui.Button(Loc.GetString("imperial-ntos-atmos-refresh"), () => Send(new ImperialNtosAtmosRefreshMessage()), icon: "sync"), list));
    }
}

/// <summary>Plexagon HR Core: места должностей станции.</summary>
public sealed partial class ImperialNtosJobsUi : ImperialNtosFragment
{
    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not ImperialNtosJobsUiState jobs)
            return;
        Root.RemoveAllChildren();
        if (!jobs.Authorized)
            Root.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-ntos-jobs-unauthorized"), Tgui.Average));
        var list = Tgui.VBox(2);
        foreach (var job in jobs.Jobs)
        {
            var id = job.Id;
            var row = Tgui.HBox(4);
            var name = Tgui.Text(job.Name);
            name.HorizontalExpand = true;
            row.AddChild(name);
            row.AddChild(Tgui.Text(job.Slots?.ToString() ?? "∞", Tgui.Label));
            var finite = job.Slots != null;
            row.AddChild(Tgui.Button("-", () => Send(new ImperialNtosJobsAdjustMessage(id, -1)), Tgui.Bad, disabled: !jobs.Authorized || !finite || job.Slots <= 0));
            row.AddChild(Tgui.Button("+", () => Send(new ImperialNtosJobsAdjustMessage(id, 1)), Tgui.Green, disabled: !jobs.Authorized || !finite));
            list.AddChild(row);
        }
        Root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-ntos-jobs-title"), null, list));
    }
}
