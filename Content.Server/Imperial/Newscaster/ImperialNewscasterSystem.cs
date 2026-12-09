using System.Linq;
using Content.Server.Administration;
using Content.Server.Chat.Systems;
using Content.Server.Imperial.Cargo;
using Content.Server.Power.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Imperial.Newscaster;
using Content.Shared.Imperial.Vending;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using Content.Shared.UserInterface;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.Newscaster;

/// <summary>
/// /obj/machinery/newscaster и /obj/item/newspaper TG: терминал с каналами, статьями, комментариями, цензурой,
/// ордерами на арест, печатью газет и доской заказов.
/// </summary>
public sealed class ImperialNewscasterSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly ImperialNewsNetworkSystem _news = default!;
    [Dependency] private readonly SharedIdCardSystem _idCard = default!;
    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly ImperialBankSystem _bank = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly AppearanceSystem _appearance = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly SharedToolSystem _tools = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly QuickDialogSystem _dialog = default!;

    /// <summary>ALERT_DELAY.</summary>
    private static readonly TimeSpan AlertDelay = TimeSpan.FromSeconds(50);

    private static readonly SoundSpecifier NewsSound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");
    private static readonly SoundSpecifier WantedSound = new SoundPathSpecifier("/Audio/Machines/warning_buzzer.ogg");
    private static readonly SoundSpecifier DenySound = new SoundPathSpecifier("/Audio/Machines/buzz-sigh.ogg");
    private static readonly SoundSpecifier BountySound = new SoundPathSpecifier("/Audio/Effects/kaching.ogg");
    private static readonly SoundSpecifier PageSound = new SoundCollectionSpecifier("ImperialPageTurn");
    private static readonly ProtoId<TagPrototype> WriteTag = "Write";
    private static readonly ProtoId<Content.Shared.Tools.ToolQualityPrototype> Welding = "Welding";

    private const int MaxName = 42;
    private const int MaxText = 2048;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialNewsChangedEvent>(OnNewsChanged);

        SubscribeLocalEvent<ImperialNewscasterComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<ImperialNewscasterComponent, PowerChangedEvent>((u, c, a) => UpdateVisuals((u, c)));
        SubscribeLocalEvent<ImperialNewscasterComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<ImperialNewscasterComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ImperialNewscasterComponent, ImperialNewscasterRepairDoAfterEvent>(OnRepaired);
        SubscribeLocalEvent<ImperialNewscasterComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<ImperialNewscasterComponent, BoundUIOpenedEvent>((u, c, a) => UpdateUi((u, c)));
        SubscribeLocalEvent<ImperialNewscasterComponent, ExaminedEvent>(OnExamined);

        Subs.BuiEvents<ImperialNewscasterComponent>(ImperialNewscasterUiKey.Key, subs =>
        {
            subs.Event<ImperialNewscasterSetChannelMessage>(OnSetChannel);
            subs.Event<ImperialNewscasterCreateChannelMessage>(OnCreateChannel);
            subs.Event<ImperialNewscasterCreateStoryMessage>(OnCreateStory);
            subs.Event<ImperialNewscasterCommentMessage>(OnComment);
            subs.Event<ImperialNewscasterActionMessage>(OnAction);
            subs.Event<ImperialNewscasterCensorMessage>(OnCensor);
            subs.Event<ImperialNewscasterWantedMessage>(OnWanted);
            subs.Event<ImperialNewscasterBountyMessage>(OnBounty);
        });

        SubscribeLocalEvent<ImperialNewspaperComponent, MapInitEvent>(OnNewspaperInit);
        SubscribeLocalEvent<ImperialNewspaperComponent, BoundUIOpenedEvent>((u, c, a) => UpdateNewspaper((u, c)));
        SubscribeLocalEvent<ImperialNewspaperComponent, InteractUsingEvent>(OnNewspaperInteract);
        Subs.BuiEvents<ImperialNewspaperComponent>(ImperialNewscasterUiKey.Newspaper, subs =>
            subs.Event<ImperialNewspaperPageMessage>(OnNewspaperPage));
    }

    // ───────────── Терминал: состояние ─────────────

    private void OnMapInit(Entity<ImperialNewscasterComponent> ent, ref MapInitEvent args) => UpdateVisuals(ent);

    private bool Working(Entity<ImperialNewscasterComponent> ent)
    {
        return !ent.Comp.Broken && (!TryComp<ApcPowerReceiverComponent>(ent, out var power) || power.Powered);
    }

    private void UpdateVisuals(Entity<ImperialNewscasterComponent> ent)
    {
        var screen = !Working(ent) ? ImperialNewscasterScreen.Off
            : _news.Wanted.Active ? ImperialNewscasterScreen.Wanted : ImperialNewscasterScreen.Normal;
        _appearance.SetData(ent, ImperialNewscasterVisuals.Screen, screen);
        _appearance.SetData(ent, ImperialNewscasterVisuals.Alert, ent.Comp.AlertUntil != null && screen != ImperialNewscasterScreen.Off);
    }

    private void OnOpenAttempt(Entity<ImperialNewscasterComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!Working(ent))
            args.Cancel();
    }

    /// <summary>news_alert: срочные новости или ордер — терминалы говорят, пищат и мигают.</summary>
    private void OnNewsChanged(ref ImperialNewsChangedEvent ev)
    {
        var query = EntityQueryEnumerator<ImperialNewscasterComponent>();
        while (query.MoveNext(out var uid, out var caster))
        {
            var ent = (uid, caster);
            if (Working(ent))
            {
                if (ev.AlertChannel is { } channel)
                {
                    _chat.TrySendInGameICMessage(uid, Loc.GetString("imperial-newscaster-breaking", ("channel", channel)), InGameICChatType.Speak, ChatTransmitRange.Normal);
                    _audio.PlayPvs(NewsSound, uid, AudioParams.Default.WithVolume(-2));
                    caster.AlertUntil = _timing.CurTime + AlertDelay;
                }
                else if (ev.WantedAlert)
                {
                    _chat.TrySendInGameICMessage(uid, Loc.GetString("imperial-newscaster-wanted-alert"), InGameICChatType.Speak, ChatTransmitRange.Normal);
                    _audio.PlayPvs(WantedSound, uid, AudioParams.Default.WithVolume(-2));
                    caster.AlertUntil = _timing.CurTime + AlertDelay;
                }
            }
            UpdateVisuals(ent);
            UpdateUi(ent);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ImperialNewscasterComponent>();
        while (query.MoveNext(out var uid, out var caster))
        {
            if (caster.AlertUntil is not { } until || now < until)
                continue;
            caster.AlertUntil = null;
            UpdateVisuals((uid, caster));
        }
    }

    private void UpdateUi(Entity<ImperialNewscasterComponent> ent)
    {
        if (!_ui.IsUiOpen(ent.Owner, ImperialNewscasterUiKey.Key))
            return;
        foreach (var actor in _ui.GetActors(ent.Owner, ImperialNewscasterUiKey.Key).ToList())
        {
            // Окно открывает только один человек: состояние собирается под него.
            _ui.SetUiState(ent.Owner, ImperialNewscasterUiKey.Key, State(ent, actor));
            break;
        }
    }

    private ImperialNewscasterBuiState State(Entity<ImperialNewscasterComponent> ent, EntityUid user)
    {
        var (name, job) = Identity(user);
        var access = _access.FindAccessTags(user).Select(a => a.Id).ToHashSet();
        var account = _bank.AccountOf(user);
        if (ent.Comp.ViewingChannel is { } viewing && _news.Channel(viewing) == null)
            ent.Comp.ViewingChannel = null;
        return new ImperialNewscasterBuiState
        {
            UserName = name ?? Loc.GetString("imperial-newscaster-unknown"),
            UserJob = job ?? "N/A",
            HasAccount = account != null,
            AccountId = account?.Id ?? 0,
            AdminMode = access.Contains(ent.Comp.AdminAccess),
            SecurityMode = access.Contains(ent.Comp.SecurityAccess),
            HasPhoto = ent.Comp.Photo != null,
            Paper = ent.Comp.Paper,
            Viewing = ent.Comp.ViewingChannel,
            Channels = _news.Channels.Select(c => _news.ToData(c, c.Id == ent.Comp.ViewingChannel)).ToList(),
            Wanted = _news.ToData(_news.Wanted),
            Requests = _news.Requests.Select(r => new ImperialNewsRequestData
            {
                Owner = r.Owner,
                Value = r.Value,
                Description = r.Description,
                AccountId = r.AccountId,
                Applicants = r.Applicants.Select(a => new ImperialNewsApplicantData
                {
                    AccountId = a,
                    Name = _bank.Get(a)?.Holder ?? "?",
                }).ToList(),
            }).ToList(),
        };
    }

    /// <summary>Имя и должность с ID-карты в руке или на поясе (get_idcard).</summary>
    private (string? Name, string? Job) Identity(EntityUid user)
    {
        if (!_idCard.TryFindIdCard(user, out var card))
            return (null, null);
        return (card.Comp.FullName, card.Comp.LocalizedJobTitle);
    }

    private string? Username(EntityUid user) => Identity(user).Name;

    // ───────────── Терминал: действия ─────────────

    private void OnSetChannel(Entity<ImperialNewscasterComponent> ent, ref ImperialNewscasterSetChannelMessage args)
    {
        if (_news.Channel(args.Channel) == null)
            return;
        ent.Comp.ViewingChannel = args.Channel;
        UpdateUi(ent);
    }

    /// <summary>start_create_channel + create_channel: один канал на автора, имя уникально.</summary>
    private void OnCreateChannel(Entity<ImperialNewscasterComponent> ent, ref ImperialNewscasterCreateChannelMessage args)
    {
        var user = args.Actor;
        if (Username(user) is not { } author)
        {
            _popup.PopupEntity(Loc.GetString("imperial-newscaster-no-id"), ent, user);
            return;
        }
        var name = Clean(args.Name, MaxName);
        var description = Clean(args.Description, 512);
        if (name.Length == 0 || description.Length == 0)
            return;
        if (_news.Channels.Any(c => (c.AuthorCensored ? Loc.GetString("imperial-news-redacted") : c.Author) == author))
        {
            _popup.PopupEntity(Loc.GetString("imperial-newscaster-has-channel"), ent, user);
            return;
        }
        if (_news.Channel(name) != null)
        {
            _popup.PopupEntity(Loc.GetString("imperial-newscaster-channel-exists"), ent, user);
            return;
        }
        var channel = _news.CreateChannel(name, author, description, args.Locked);
        ent.Comp.ViewingChannel = channel.Id;
        UpdateUi(ent);
    }

    /// <summary>create_story: в закрытый канал пишет только автор, в цензурированный — никто.</summary>
    private void OnCreateStory(Entity<ImperialNewscasterComponent> ent, ref ImperialNewscasterCreateStoryMessage args)
    {
        var user = args.Actor;
        if (_news.Channel(args.Channel) is not { } channel || Username(user) is not { } author)
            return;
        if (channel.Censored || channel.Locked && channel.Author != author)
            return;
        var body = Clean(args.Body, MaxText);
        if (body.Length <= 1)
            return;
        _news.SubmitArticle(channel.Name, author, body, ent.Comp.Photo);
        ent.Comp.Photo = null;
        ent.Comp.ViewingChannel = channel.Id;
        UpdateUi(ent);
    }

    private void OnComment(Entity<ImperialNewscasterComponent> ent, ref ImperialNewscasterCommentMessage args)
    {
        if (_news.Message(args.Message) is not { } message || Username(args.Actor) is not { } author)
            return;
        if (message.CensoredAuthor || message.CensoredBody)
            return;
        var body = Clean(args.Body, 512);
        if (body.Length == 0)
            return;
        _news.SubmitComment(message, author, body);
    }

    private void OnAction(Entity<ImperialNewscasterComponent> ent, ref ImperialNewscasterActionMessage args)
    {
        var user = args.Actor;
        switch (args.Action)
        {
            case ImperialNewscasterAction.TogglePhoto:
                TogglePhoto(ent, user);
                break;
            case ImperialNewscasterAction.PrintNewspaper:
                Print(ent, user);
                break;
            case ImperialNewscasterAction.ClearWanted:
                if (!HasAccess(ent, user, ent.Comp.SecurityAccess))
                    return;
                _news.ClearWanted();
                break;
            case ImperialNewscasterAction.ClearAccount:
                break;
        }
        UpdateUi(ent);
    }

    /// <summary>toggle_photo: фото из руки или сброс выбранного.</summary>
    private void TogglePhoto(Entity<ImperialNewscasterComponent> ent, EntityUid user)
    {
        if (ent.Comp.Photo != null)
        {
            ent.Comp.Photo = null;
            _popup.PopupEntity(Loc.GetString("imperial-newscaster-photo-cleared"), ent, user);
            return;
        }
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (!TryComp<ImperialPhotoComponent>(held, out var photo) || photo.Image.Length == 0)
                continue;
            ent.Comp.Photo = photo.Image;
            _popup.PopupEntity(Loc.GetString("imperial-newscaster-photo-selected"), ent, user);
            return;
        }
        _popup.PopupEntity(Loc.GetString("imperial-newscaster-photo-none"), ent, user);
    }

    /// <summary>print_paper: газета — снимок сети на сейчас.</summary>
    private void Print(Entity<ImperialNewscasterComponent> ent, EntityUid user)
    {
        if (ent.Comp.Paper <= 0)
        {
            _popup.PopupEntity(Loc.GetString("imperial-newscaster-no-paper"), ent);
            return;
        }
        ent.Comp.Paper--;
        var paper = Spawn(ent.Comp.Newspaper, Transform(ent).Coordinates);
        _audio.PlayPvs(PageSound, ent);
        _hands.TryPickupAnyHand(user, paper);
    }

    private bool HasAccess(Entity<ImperialNewscasterComponent> ent, EntityUid user, string access)
    {
        if (_access.FindAccessTags(user).Any(a => a.Id == access))
            return true;
        _chat.TrySendInGameICMessage(ent, Loc.GetString("imperial-newscaster-no-clearance"), InGameICChatType.Speak, ChatTransmitRange.Normal);
        return false;
    }

    /// <summary>storyCensor / authorCensor / channelDNotice.</summary>
    private void OnCensor(Entity<ImperialNewscasterComponent> ent, ref ImperialNewscasterCensorMessage args)
    {
        if (!HasAccess(ent, args.Actor, ent.Comp.AdminAccess))
            return;
        switch (args.Kind)
        {
            case ImperialNewscasterCensor.Story when _news.Message(args.Id) is { } story:
                story.CensoredBody = !story.CensoredBody;
                break;
            case ImperialNewscasterCensor.Author when _news.Message(args.Id) is { } byAuthor:
                byAuthor.CensoredAuthor = !byAuthor.CensoredAuthor;
                break;
            case ImperialNewscasterCensor.Channel when _news.Channel(args.Id) is { } channel:
                channel.Censored = !channel.Censored;
                ent.Comp.ViewingChannel = channel.Id;
                break;
            default:
                return;
        }
        _news.LastAction++;
        _news.Changed(null);
    }

    private void OnWanted(Entity<ImperialNewscasterComponent> ent, ref ImperialNewscasterWantedMessage args)
    {
        if (!HasAccess(ent, args.Actor, ent.Comp.SecurityAccess))
            return;
        var criminal = Clean(args.Criminal, MaxName);
        var crime = Clean(args.Crime, 512);
        if (criminal.Length == 0 || crime.Length == 0)
            return;
        _news.SubmitWanted(criminal, crime, Username(args.Actor) ?? Loc.GetString("imperial-newscaster-unknown"), ent.Comp.Photo);
        ent.Comp.Photo = null;
    }

    // ───────────── Доска заказов ─────────────

    private void OnBounty(Entity<ImperialNewscasterComponent> ent, ref ImperialNewscasterBountyMessage args)
    {
        Bounty(ent, args.Actor, args.Action, args.Request, args.Applicant, args.Value, args.Text);
    }

    /// <summary>Действия доски заказов: терминал и программа КПК. Говорит и пищит устройство.</summary>
    public void Bounty(EntityUid ent, EntityUid actor, ImperialNewscasterBountyAction action, int requestArg, int applicant, int value, string textArg)
    {
        var account = _bank.AccountOf(actor);
        var requestId = requestArg;
        var request = _news.Requests.FirstOrDefault(r => r.AccountId == requestId);
        switch (action)
        {
            case ImperialNewscasterBountyAction.Create:
            {
                var text = Clean(textArg, 512);
                if (account == null || text.Length == 0)
                {
                    Deny(ent);
                    return;
                }
                if (_news.Requests.Any(r => r.AccountId == account.Id))
                {
                    Say(ent, Loc.GetString("imperial-newscaster-bounty-exists"));
                    return;
                }
                _news.Requests.Add(new NewsRequest
                {
                    Owner = account.Holder,
                    Value = Math.Clamp(value, 1, 1000),
                    Description = text,
                    AccountId = account.Id,
                });
                // Все доски объявлений сообщают о новом заказе.
                var boards = EntityQueryEnumerator<ImperialNewscasterComponent>();
                while (boards.MoveNext(out var board, out var boardComp))
                {
                    if (!Working((board, boardComp)))
                        continue;
                    Say(board, Loc.GetString("imperial-newscaster-bounty-added"));
                    _audio.PlayPvs(BountySound, board, AudioParams.Default.WithVolume(-6));
                }
                break;
            }
            case ImperialNewscasterBountyAction.Apply:
                if (account == null)
                {
                    Say(ent, Loc.GetString("imperial-newscaster-no-account"));
                    return;
                }
                if (request == null || request.AccountId == account.Id || request.Applicants.Contains(account.Id))
                {
                    Deny(ent);
                    return;
                }
                request.Applicants.Add(account.Id);
                break;
            case ImperialNewscasterBountyAction.Pay:
            {
                if (account == null || request == null || request.AccountId != account.Id || account.Balance < request.Value ||
                    _bank.Get(applicant) is not { } target)
                {
                    Deny(ent);
                    return;
                }
                _bank.Transfer(account, target, request.Value);
                Say(ent, Loc.GetString("imperial-newscaster-bounty-paid", ("value", request.Value)));
                _news.Requests.Remove(request);
                break;
            }
            case ImperialNewscasterBountyAction.Delete:
                if (account == null || request == null || request.AccountId != account.Id)
                {
                    Deny(ent);
                    return;
                }
                Say(ent, Loc.GetString("imperial-newscaster-bounty-deleted"));
                _news.Requests.Remove(request);
                break;
        }
        _news.Changed(null);
    }

    private void Deny(EntityUid uid) => _audio.PlayPvs(DenySound, uid, AudioParams.Default.WithVolume(-6));

    private void Say(EntityUid uid, string text) =>
        _chat.TrySendInGameICMessage(uid, text, InGameICChatType.Speak, ChatTransmitRange.Normal);

    private static string Clean(string text, int max)
    {
        text = text.Trim();
        return text.Length > max ? text[..max] : text;
    }

    // ───────────── Бумага, ремонт, урон ─────────────

    private void OnInteractUsing(Entity<ImperialNewscasterComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        // Бумага заряжается в лоток для печати газет.
        if (HasComp<PaperComponent>(args.Used) && !HasComp<ImperialNewspaperComponent>(args.Used))
        {
            args.Handled = true;
            ent.Comp.Paper++;
            QueueDel(args.Used);
            _popup.PopupEntity(Loc.GetString("imperial-newscaster-paper-inserted", ("count", ent.Comp.Paper)), ent, args.User);
            UpdateUi(ent);
            return;
        }
        // welder_act: сломанный терминал заваривается.
        if (ent.Comp.Broken && _tools.HasQuality(args.Used, Welding))
        {
            args.Handled = _tools.UseTool(args.Used, args.User, ent, ent.Comp.InteractUsingDoAfterDelay, Welding, new ImperialNewscasterRepairDoAfterEvent(), fuel: 1);
        }
    }

    private void OnRepaired(Entity<ImperialNewscasterComponent> ent, ref ImperialNewscasterRepairDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;
        _damage.SetAllDamage(ent.Owner, 0);
        ent.Comp.Broken = false;
        _popup.PopupEntity(Loc.GetString("imperial-newscaster-repaired"), ent, args.User);
        UpdateVisuals(ent);
    }

    /// <summary>update_overlays: трещины по здоровью, ниже 25% — сломан.</summary>
    private void OnDamaged(Entity<ImperialNewscasterComponent> ent, ref DamageChangedEvent args)
    {
        var damage = _damage.GetTotalDamage(ent.Owner).Float();
        var percent = 100f - damage / 2f;
        var cracks = percent switch
        {
            >= 75 => 0,
            >= 50 => 1,
            >= 25 => 2,
            _ => 3,
        };
        _appearance.SetData(ent, ImperialNewscasterVisuals.Cracks, cracks);
        var broken = damage >= ent.Comp.BreakDamage;
        if (broken == ent.Comp.Broken)
            return;
        ent.Comp.Broken = broken;
        if (broken)
            _ui.CloseUi(ent.Owner, ImperialNewscasterUiKey.Key);
        UpdateVisuals(ent);
    }

    private void OnExamined(Entity<ImperialNewscasterComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("imperial-newscaster-examine-paper", ("count", ent.Comp.Paper)));
        if (ent.Comp.Broken)
            args.PushMarkup(Loc.GetString("imperial-newscaster-examine-broken"));
    }

    // ───────────── Газета ─────────────

    private void OnNewspaperInit(Entity<ImperialNewspaperComponent> ent, ref MapInitEvent args)
    {
        // Снимок сети на момент печати: позже вышедшее в газету не попадёт.
        var upTo = _news.LastAction;
        ent.Comp.Channels = _news.Channels.Select(c => _news.ToData(c, true, upTo)).ToList();
        ent.Comp.Wanted = _news.Wanted.Active ? _news.ToData(_news.Wanted) : null;
    }

    private void UpdateNewspaper(Entity<ImperialNewspaperComponent> ent)
    {
        _ui.SetUiState(ent.Owner, ImperialNewscasterUiKey.Newspaper, new ImperialNewspaperBuiState
        {
            Page = ent.Comp.Page,
            Channels = ent.Comp.Channels,
            Wanted = ent.Comp.Wanted,
            Scribble = ent.Comp.ScribblePage == ent.Comp.Page ? ent.Comp.Scribble : null,
        });
    }

    private void OnNewspaperPage(Entity<ImperialNewspaperComponent> ent, ref ImperialNewspaperPageMessage args)
    {
        var page = Math.Clamp(ent.Comp.Page + Math.Sign(args.Delta), 0, ent.Comp.Channels.Count + 1);
        if (page == ent.Comp.Page)
            return;
        ent.Comp.Page = page;
        _audio.PlayPvs(PageSound, ent);
        UpdateNewspaper(ent);
    }

    /// <summary>Ручкой можно написать что-то на одной странице.</summary>
    private void OnNewspaperInteract(Entity<ImperialNewspaperComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tag.HasTag(args.Used, WriteTag) || !TryComp<ActorComponent>(args.User, out var actor))
            return;
        args.Handled = true;
        if (ent.Comp.ScribblePage == ent.Comp.Page)
        {
            _popup.PopupEntity(Loc.GetString("imperial-newspaper-already-scribbled"), ent, args.User);
            return;
        }
        var page = ent.Comp.Page;
        var user = args.User;
        _dialog.OpenDialog(actor.PlayerSession, Loc.GetString("imperial-newspaper-scribble-title"), Loc.GetString("imperial-newspaper-scribble-prompt"),
            (LongString text) =>
            {
                if (TerminatingOrDeleted(ent) || string.IsNullOrWhiteSpace(text.String))
                    return;
                ent.Comp.ScribblePage = page;
                ent.Comp.Scribble = Clean(text.String, 512);
                _popup.PopupEntity(Loc.GetString("imperial-newspaper-scribbled"), ent, user);
                UpdateNewspaper(ent);
            });
    }
}
