using System.IO;
using System.Linq;
using System.Numerics;
using Content.Client.Imperial.UI;
using Content.Shared.Imperial.Newscaster;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client.Imperial.Newscaster;

/// <summary>Окно терминала новостей: вкладки «Новости» и «Доска заказов» (Newscaster.jsx TG).</summary>
public sealed class ImperialNewscasterBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private ImperialNewscasterWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<ImperialNewscasterWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.Send = SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is ImperialNewscasterBuiState news)
            _window?.Update(news);
    }
}

public sealed class ImperialNewscasterWindow : DefaultWindow
{
    [Dependency] private readonly IClyde _clyde = default!;

    public Action<BoundUserInterfaceMessage>? Send;

    private readonly BoxContainer _root;
    private ImperialNewscasterBuiState? _state;
    private bool _bountyTab;
    private readonly Dictionary<int, Texture> _photos = new();

    public ImperialNewscasterWindow()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(760, 620);
        SetSize = new Vector2(820, 700);
        _root = Tgui.VBox(6);
        _root.Margin = new Thickness(6);
        Contents.AddChild(Tgui.Window(_root, scrollable: false));
    }

    public void Update(ImperialNewscasterBuiState state)
    {
        _state = state;
        Rebuild();
    }

    private void Rebuild()
    {
        _root.RemoveAllChildren();
        if (_state is not { } state)
            return;

        var tabs = new TguiTabs();
        tabs.AddTab(Loc.GetString("imperial-newscaster-tab-news"), "newspaper", !_bountyTab, () => { _bountyTab = false; Rebuild(); });
        tabs.AddTab(Loc.GetString("imperial-newscaster-tab-bounty"), "coins", _bountyTab, () => { _bountyTab = true; Rebuild(); });
        _root.AddChild(tabs);

        if (_bountyTab)
            BuildBounty(state);
        else
            BuildNews(state);
    }

    // ───────────── Новости ─────────────

    private void BuildNews(ImperialNewscasterBuiState state)
    {
        var top = Tgui.HBox(6);
        top.VerticalExpand = false;
        top.MinHeight = 250;

        // Слева — список каналов (NewscasterChannelSelector).
        var list = Tgui.VBox(2);
        var wanted = state.Wanted;
        list.AddChild(Tgui.Button(Loc.GetString("imperial-newscaster-wanted-tab"), OpenWanted,
            wanted is { Active: true } ? Tgui.Red : Tgui.Grey, fluid: true, icon: wanted is { Active: true } ? "skull" : null));
        foreach (var channel in state.Channels)
        {
            var id = channel.Id;
            list.AddChild(Tgui.Button(channel.Name, () => Send?.Invoke(new ImperialNewscasterSetChannelMessage(id)),
                state.Viewing == id ? Tgui.Primary : channel.Censored ? Tgui.Bad : Tgui.Section, fluid: true,
                icon: channel.Censored ? "ban" : null));
        }
        list.AddChild(Tgui.Button(Loc.GetString("imperial-newscaster-create-channel"), OpenCreateChannel, Tgui.Green, fluid: true));
        var listScroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, MinWidth = 240, Children = { list } };
        top.AddChild(Tgui.MakeSection(Loc.GetString("imperial-newscaster-channels"), null, listScroll));

        // Справа — пользователь и карточка канала (NewscasterChannelBox).
        var right = Tgui.VBox(6);
        right.HorizontalExpand = true;
        right.AddChild(Tgui.MakeSection(null, null, Tgui.LabeledList(
            (Loc.GetString("imperial-newscaster-user"), Tgui.Text(state.UserName)),
            (Loc.GetString("imperial-newscaster-job"), Tgui.Text(state.UserJob)))));

        var viewing = state.Channels.FirstOrDefault(c => c.Id == state.Viewing);
        var box = Tgui.VBox(6);
        box.VerticalExpand = true;
        if (viewing == null)
        {
            box.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-welcome"), Tgui.Label, italic: true));
        }
        else if (viewing.Censored)
        {
            box.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-newscaster-dnotice"), Tgui.Bad));
        }
        else
        {
            box.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(viewing.Description)));
            box.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-channel-author", ("author", viewing.AuthorCensored ? Loc.GetString("imperial-news-redacted") : viewing.Author)), Tgui.Label));
        }

        var canWrite = viewing != null && !viewing.Censored && (!viewing.Locked || viewing.Author == state.UserName);
        var buttons = Tgui.HBox(4);
        buttons.AddChild(Tgui.Button(Loc.GetString("imperial-newscaster-submit-story"), () => OpenStory(viewing!.Id), disabled: !canWrite, icon: "print"));
        buttons.AddChild(Tgui.Button(state.HasPhoto ? Loc.GetString("imperial-newscaster-photo-remove") : Loc.GetString("imperial-newscaster-photo-select"),
            () => Send?.Invoke(new ImperialNewscasterActionMessage(ImperialNewscasterAction.TogglePhoto)),
            state.HasPhoto ? Tgui.Green : null, disabled: !canWrite, icon: "camera"));
        if (state.AdminMode && viewing != null)
        {
            var id = viewing.Id;
            buttons.AddChild(Tgui.Button(Loc.GetString("imperial-newscaster-dnotice-button"),
                () => Send?.Invoke(new ImperialNewscasterCensorMessage(ImperialNewscasterCensor.Channel, id)), Tgui.Bad, icon: "ban",
                tooltip: Loc.GetString("imperial-newscaster-dnotice-tooltip")));
        }
        box.AddChild(buttons);
        box.AddChild(Tgui.Button(Loc.GetString("imperial-newscaster-print", ("paper", state.Paper)),
            () => Send?.Invoke(new ImperialNewscasterActionMessage(ImperialNewscasterAction.PrintNewspaper)),
            disabled: state.Paper <= 0, icon: "newspaper", tooltip: state.Paper <= 0 ? Loc.GetString("imperial-newscaster-insert-paper") : null));
        box.VerticalExpand = true;
        right.AddChild(Tgui.MakeSection(viewing?.Name ?? Loc.GetString("imperial-newscaster-network"), null, box));
        top.AddChild(right);
        _root.AddChild(top);

        // Снизу — статьи канала (NewscasterChannelMessages).
        var messages = Tgui.VBox(8);
        if (viewing is { Censored: true })
        {
            messages.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-newscaster-comments-blocked"), Tgui.Bad));
        }
        else if (viewing != null)
        {
            foreach (var message in viewing.Messages)
                messages.AddChild(BuildMessage(state, viewing, message));
            if (viewing.Messages.Count == 0)
                messages.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-no-stories"), Tgui.Label, italic: true));
        }
        _root.AddChild(new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { messages } });
    }

    private Control BuildMessage(ImperialNewscasterBuiState state, ImperialNewsChannelData channel, ImperialNewsMessageData message)
    {
        var id = message.Id;
        var buttons = Tgui.HBox(2);
        if (state.AdminMode)
        {
            buttons.AddChild(Tgui.Button(string.Empty, () => Send?.Invoke(new ImperialNewscasterCensorMessage(ImperialNewscasterCensor.Story, id)),
                Tgui.Bad, icon: "comment-slash", tooltip: Loc.GetString("imperial-newscaster-censor-story")));
            buttons.AddChild(Tgui.Button(string.Empty, () => Send?.Invoke(new ImperialNewscasterCensorMessage(ImperialNewscasterCensor.Author, id)),
                Tgui.Bad, icon: "user-slash", tooltip: Loc.GetString("imperial-newscaster-censor-author")));
        }
        var canComment = !message.CensoredAuthor && !message.CensoredBody && state.UserName != Loc.GetString("imperial-newscaster-unknown") &&
                         (!channel.Locked || channel.Author == state.UserName);
        buttons.AddChild(Tgui.Button(string.Empty, () => OpenComment(id), disabled: !canComment, icon: "comment",
            tooltip: Loc.GetString("imperial-newscaster-comment")));

        var title = message.CensoredAuthor
            ? Loc.GetString("imperial-newscaster-by-redacted")
            : Loc.GetString("imperial-newscaster-by", ("author", message.Author), ("time", message.Time));
        var body = Tgui.VBox(4);
        if (message.CensoredBody)
        {
            body.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-newscaster-story-censored"), Tgui.Bad));
        }
        else
        {
            body.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(message.Body)));
            if (message.Photo is { Length: > 0 } photo && Photo(id, photo) is { } texture)
                body.AddChild(new TextureRect { Texture = texture, TextureScale = new Vector2(2, 2), Stretch = TextureRect.StretchMode.KeepCentered, HorizontalAlignment = HAlignment.Left });
        }
        foreach (var comment in message.Comments)
        {
            var quote = Tgui.VBox(2);
            quote.Margin = new Thickness(16, 2, 0, 2);
            quote.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-by", ("author", comment.Author), ("time", comment.Time)), Tgui.Label, italic: true));
            quote.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(comment.Body)));
            body.AddChild(quote);
        }
        return Tgui.MakeSection(title, buttons, body);
    }

    private Texture? Photo(int id, byte[] png)
    {
        if (_photos.TryGetValue(id, out var cached))
            return cached;
        try
        {
            using var stream = new MemoryStream(png);
            var texture = _clyde.LoadTextureFromPNGStream(stream, "imperial-news-photo");
            _photos[id] = texture;
            return texture;
        }
        catch
        {
            return null;
        }
    }

    // ───────────── Доска заказов (BountyBoard TG) ─────────────

    private void BuildBounty(ImperialNewscasterBuiState state)
    {
        _root.AddChild(Tgui.MakeSection(null, null, Tgui.LabeledList(
            (Loc.GetString("imperial-newscaster-user"), Tgui.Text(state.UserName)),
            (Loc.GetString("imperial-newscaster-account"), Tgui.Text(state.HasAccount ? $"#{state.AccountId}" : Loc.GetString("imperial-newscaster-no-account-short"), state.HasAccount ? null : Tgui.Bad)))));

        var list = Tgui.VBox(6);
        foreach (var request in state.Requests)
        {
            var reqId = request.AccountId;
            var mine = state.HasAccount && request.AccountId == state.AccountId;
            var content = Tgui.VBox(4);
            content.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(request.Description)));
            foreach (var applicant in request.Applicants)
            {
                var appId = applicant.AccountId;
                var row = Tgui.HBox(4);
                row.AddChild(Tgui.Text(applicant.Name));
                if (mine)
                    row.AddChild(Tgui.Button(Loc.GetString("imperial-newscaster-bounty-pay"),
                        () => Send?.Invoke(new ImperialNewscasterBountyMessage(ImperialNewscasterBountyAction.Pay, reqId, appId)), Tgui.Green, icon: "coins"));
                content.AddChild(row);
            }
            var buttons = Tgui.HBox(4);
            if (mine)
                buttons.AddChild(Tgui.Button(Loc.GetString("imperial-newscaster-bounty-delete"),
                    () => Send?.Invoke(new ImperialNewscasterBountyMessage(ImperialNewscasterBountyAction.Delete, reqId)), Tgui.Bad, icon: "trash"));
            else
                buttons.AddChild(Tgui.Button(Loc.GetString("imperial-newscaster-bounty-apply"),
                    () => Send?.Invoke(new ImperialNewscasterBountyMessage(ImperialNewscasterBountyAction.Apply, reqId)), disabled: !state.HasAccount, icon: "hand-paper"));
            list.AddChild(Tgui.MakeSection(Loc.GetString("imperial-newscaster-bounty-title", ("owner", request.Owner), ("value", request.Value)), buttons, content));
        }
        if (state.Requests.Count == 0)
            list.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-bounty-none"), Tgui.Label, italic: true));
        _root.AddChild(new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { list } });

        // Новый заказ: описание и награда.
        var text = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("imperial-newscaster-bounty-text") };
        var value = new LineEdit { MinWidth = 80, Text = "1" };
        var create = Tgui.HBox(4);
        create.AddChild(text);
        create.AddChild(value);
        create.AddChild(Tgui.Button(Loc.GetString("imperial-newscaster-bounty-create"), () =>
        {
            int.TryParse(value.Text, out var amount);
            Send?.Invoke(new ImperialNewscasterBountyMessage(ImperialNewscasterBountyAction.Create, value: amount, text: text.Text));
        }, Tgui.Green, disabled: !state.HasAccount, icon: "plus"));
        _root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-newscaster-bounty-new"), null, create));
    }

    // ───────────── Диалоги ─────────────

    private void OpenCreateChannel()
    {
        var name = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("imperial-newscaster-channel-name") };
        var desc = new TextEdit { HorizontalExpand = true, MinHeight = 120 };
        var locked = true;
        var lockButton = Tgui.Button(Loc.GetString("imperial-newscaster-private"), null, Tgui.Primary);
        lockButton.OnPressed += _ =>
        {
            locked = !locked;
            lockButton.TextLabel.Text = Loc.GetString(locked ? "imperial-newscaster-private" : "imperial-newscaster-public");
        };
        Dialog(Loc.GetString("imperial-newscaster-create-channel"), Tgui.VBox(6,
            Tgui.Text(Loc.GetString("imperial-newscaster-channel-name-prompt")), name,
            Tgui.Text(Loc.GetString("imperial-newscaster-channel-desc-prompt")), desc,
            Tgui.HBox(4, Tgui.Text(Loc.GetString("imperial-newscaster-channel-access")), lockButton)),
            () => Send?.Invoke(new ImperialNewscasterCreateChannelMessage(name.Text, Rope.Collapse(desc.TextRope), locked)));
    }

    private void OpenStory(int channel)
    {
        var body = new TextEdit { HorizontalExpand = true, MinHeight = 220 };
        Dialog(Loc.GetString("imperial-newscaster-submit-story"), Tgui.VBox(6, Tgui.Text(Loc.GetString("imperial-newscaster-story-prompt")), body),
            () => Send?.Invoke(new ImperialNewscasterCreateStoryMessage(channel, Rope.Collapse(body.TextRope))));
    }

    private void OpenComment(int message)
    {
        var body = new TextEdit { HorizontalExpand = true, MinHeight = 120 };
        Dialog(Loc.GetString("imperial-newscaster-comment"), Tgui.VBox(6, Tgui.Text(Loc.GetString("imperial-newscaster-comment-prompt")), body),
            () => Send?.Invoke(new ImperialNewscasterCommentMessage(message, Rope.Collapse(body.TextRope))));
    }

    /// <summary>NewscasterWantedScreen: текущий ордер и, с доступом СБ, его выдача.</summary>
    private void OpenWanted()
    {
        if (_state is not { } state)
            return;
        var content = Tgui.VBox(6);
        var wanted = state.Wanted;
        if (wanted is { Active: true })
        {
            content.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-wanted-active"), Tgui.Bad, bold: true));
            content.AddChild(Tgui.Text(wanted.Criminal, bold: true));
            content.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(wanted.Crime)));
            if (wanted.Photo is { Length: > 0 } photo && Photo(-1 - photo.Length, photo) is { } texture)
                content.AddChild(new TextureRect { Texture = texture, TextureScale = new Vector2(2, 2), Stretch = TextureRect.StretchMode.KeepCentered });
            content.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-posted-by", ("author", wanted.Author)), Tgui.Label, italic: true));
        }
        else
        {
            content.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-wanted-none"), Tgui.Label));
        }

        if (!state.SecurityMode)
        {
            if (wanted is { Active: true })
                content.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-wanted-contact"), Tgui.Label));
            Dialog(Loc.GetString("imperial-newscaster-wanted-tab"), content, null);
            return;
        }

        var criminal = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("imperial-newscaster-criminal") };
        var crime = new TextEdit { HorizontalExpand = true, MinHeight = 90 };
        content.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-criminal")));
        content.AddChild(criminal);
        content.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-crime")));
        content.AddChild(crime);
        content.AddChild(Tgui.HBox(4,
            Tgui.Button(state.HasPhoto ? Loc.GetString("imperial-newscaster-photo-remove") : Loc.GetString("imperial-newscaster-photo-attach"),
                () => Send?.Invoke(new ImperialNewscasterActionMessage(ImperialNewscasterAction.TogglePhoto)), icon: "camera"),
            Tgui.Button(Loc.GetString("imperial-newscaster-wanted-clear"),
                () => Send?.Invoke(new ImperialNewscasterActionMessage(ImperialNewscasterAction.ClearWanted)), Tgui.Bad, icon: "times")));
        Dialog(Loc.GetString("imperial-newscaster-wanted-tab"), content,
            () => Send?.Invoke(new ImperialNewscasterWantedMessage(criminal.Text, Rope.Collapse(crime.TextRope))),
            Loc.GetString("imperial-newscaster-wanted-set"));
    }

    private static void Dialog(string title, Control content, Action? onOk, string? okText = null)
    {
        var window = new DefaultWindow { Title = title, MinSize = new Vector2(420, 200) };
        var box = Tgui.VBox(8);
        box.Margin = new Thickness(8);
        box.AddChild(content);
        var buttons = Tgui.HBox(4);
        if (onOk != null)
            buttons.AddChild(Tgui.Button(okText ?? Loc.GetString("imperial-newscaster-submit"), () => { onOk(); window.Close(); }, Tgui.Green));
        buttons.AddChild(Tgui.Button(Loc.GetString("imperial-newscaster-cancel"), window.Close));
        box.AddChild(buttons);
        window.Contents.AddChild(Tgui.Window(box));
        window.OpenCentered();
    }
}

/// <summary>Окно газеты (Newspaper.tsx TG): титульный лист, каналы по страницам, розыск на последней.</summary>
public sealed class ImperialNewspaperBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private readonly IClyde _clyde = default!;

    private DefaultWindow? _window;
    private BoxContainer? _root;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.MinSize = new Vector2(460, 520);
        _root = Tgui.VBox(6);
        _root.Margin = new Thickness(8);
        _window.Contents.AddChild(Tgui.Window(_root));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not ImperialNewspaperBuiState paper || _root == null)
            return;
        _root.RemoveAllChildren();
        var last = paper.Channels.Count + 1;
        if (paper.Page == 0)
        {
            _root.AddChild(Tgui.Text(Loc.GetString("imperial-newspaper-title"), Tgui.TextColor, 20, bold: true));
            _root.AddChild(Tgui.Text(Loc.GetString("imperial-newspaper-subtitle"), Tgui.Label, italic: true));
            for (var i = 0; i < paper.Channels.Count; i++)
                _root.AddChild(Tgui.Text(Loc.GetString("imperial-newspaper-index", ("page", i + 1), ("name", paper.Channels[i].Name))));
            if (paper.Wanted != null)
                _root.AddChild(Tgui.Text(Loc.GetString("imperial-newspaper-index-wanted", ("page", last)), Tgui.Bad));
        }
        else if (paper.Page == last)
        {
            _root.AddChild(Tgui.Text(Loc.GetString("imperial-newspaper-wanted-title"), Tgui.Bad, 16, bold: true));
            if (paper.Wanted is { } wanted)
            {
                _root.AddChild(Tgui.Text(wanted.Criminal, bold: true));
                _root.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(wanted.Crime)));
                AddPhoto(wanted.Photo);
            }
            else
            {
                _root.AddChild(Tgui.Text(Loc.GetString("imperial-newspaper-no-wanted"), Tgui.Label));
            }
        }
        else if (paper.Page - 1 < paper.Channels.Count)
        {
            var channel = paper.Channels[paper.Page - 1];
            _root.AddChild(Tgui.Text(channel.Name, Tgui.TextColor, 16, bold: true));
            _root.AddChild(Tgui.Text(Loc.GetString("imperial-newscaster-channel-author", ("author", channel.AuthorCensored ? Loc.GetString("imperial-news-redacted") : channel.Author)), Tgui.Label));
            if (channel.Censored)
            {
                _root.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-newscaster-dnotice"), Tgui.Bad));
            }
            else
            {
                foreach (var message in channel.Messages)
                {
                    _root.AddChild(Tgui.Paragraph("-" + FormattedMessage.EscapeText(message.CensoredBody ? Loc.GetString("imperial-news-redacted") : message.Body)));
                    if (!message.CensoredBody)
                        AddPhoto(message.Photo);
                    _root.AddChild(Tgui.Text(Loc.GetString("imperial-newspaper-written-by", ("author", message.CensoredAuthor ? Loc.GetString("imperial-news-redacted") : message.Author)), Tgui.Label, italic: true));
                }
                if (channel.Messages.Count == 0)
                    _root.AddChild(Tgui.Text(Loc.GetString("imperial-newspaper-no-stories"), Tgui.Label, italic: true));
            }
        }
        if (paper.Scribble != null)
            _root.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-newspaper-scribble", ("text", paper.Scribble)), Tgui.Notice));

        _root.AddChild(Tgui.HBox(4,
            Tgui.Button(Loc.GetString("imperial-newspaper-prev"), () => SendMessage(new ImperialNewspaperPageMessage(-1)), disabled: paper.Page == 0, icon: "arrow-left"),
            Tgui.Text(Loc.GetString("imperial-newspaper-page", ("page", paper.Page), ("total", last)), Tgui.Label),
            Tgui.Button(Loc.GetString("imperial-newspaper-next"), () => SendMessage(new ImperialNewspaperPageMessage(1)), disabled: paper.Page == last, icon: "arrow-right")));
    }

    private void AddPhoto(byte[]? png)
    {
        if (png is not { Length: > 0 } || _root == null)
            return;
        try
        {
            using var stream = new MemoryStream(png);
            _root.AddChild(new TextureRect { Texture = _clyde.LoadTextureFromPNGStream(stream, "imperial-newspaper-photo"), TextureScale = new Vector2(2, 2), Stretch = TextureRect.StretchMode.KeepCentered });
        }
        catch
        {
            // Повреждённое фото просто не показываем.
        }
    }
}
