using System.Linq;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Server.Imperial.Newscaster;
using Content.Shared.Access.Components;
using Content.Shared.Chat;
using Content.Shared.DoAfter;
using Content.Shared.Emag.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Imperial.Library;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.Library;

/// <summary>
/// Библиотека TG (code/modules/library): консоли посетителя и библиотекаря, архив книг между сменами,
/// сканер книг, переплётчик, сканер штрихкодов, выдача книг и шкафы со случайными книгами.
/// </summary>
public sealed partial class ImperialLibrarySystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly EmagSystem _emag = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly ImperialNewsNetworkSystem _news = default!;
    [Dependency] private readonly MetaDataSystem _meta = default!;
    [Dependency] private readonly PaperSystem _paper = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;

    private static readonly ProtoId<TagPrototype> BookTag = "Book";
    private static readonly EntProtoId PrintedBook = "ImperialLibraryBookPrinted";
    private static readonly EntProtoId BibleProto = "Bible";
    private static readonly EntProtoId ForbiddenLore = "CultDagger";
    private static readonly EntProtoId RolledPoster = "ImperialLibraryPosterRolled";
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly SoundSpecifier PosterSound = new SoundPathSpecifier("/Audio/Effects/poster_being_set.ogg");

    /// <summary>printable_posters: все официальные плакаты (/obj/structure/sign/poster/official).</summary>
    public const string PrintablePosterPrefix = "PosterLegit";

    private static readonly SoundSpecifier PrinterSound = new SoundPathSpecifier("/Audio/Imperial/Library/printer.ogg");
    private static readonly SoundSpecifier BeepSound = new SoundPathSpecifier("/Audio/Imperial/Library/barcodebeep.ogg");
    private static readonly SoundSpecifier EjectSound = new SoundPathSpecifier("/Audio/Imperial/Library/eject.ogg");
    private static readonly SoundSpecifier ScanSound = new SoundPathSpecifier("/Audio/Imperial/Library/scanner.ogg");
    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/Imperial/Machines/click.ogg");

    /// <summary>PRINTER_COOLDOWN, NEWSCASTER_COOLDOWN, задержка печати 4.1 с.</summary>
    private static readonly TimeSpan PrinterCooldown = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan NewsCooldown = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PrintDelay = TimeSpan.FromSeconds(4.1);

    private const string NewsChannel = "Книжный клуб Нанотрейзен";
    private const float InventoryRange = 10f;
    private const float ScannerRange = 7f;
    private const int MaxNameLength = 42;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ImperialLibraryBookComponent, MapInitEvent>(OnBookMapInit);
        SubscribeLocalEvent<ImperialRandomBookcaseComponent, MapInitEvent>(OnBookcaseMapInit);

        SubscribeLocalEvent<ImperialLibraryVisitorConsoleComponent, BoundUIOpenedEvent>((uid, comp, _) => UpdateVisitorUi((uid, comp)));
        SubscribeLocalEvent<ImperialLibraryVisitorConsoleComponent, ImperialLibraryActionMessage>(OnVisitorAction);

        SubscribeLocalEvent<ImperialLibraryConsoleComponent, BoundUIOpenedEvent>((uid, comp, _) => OnConsoleOpened((uid, comp)));
        SubscribeLocalEvent<ImperialLibraryConsoleComponent, ImperialLibraryActionMessage>(OnConsoleAction);
        SubscribeLocalEvent<ImperialLibraryConsoleComponent, GotEmaggedEvent>(OnConsoleEmagged);

        SubscribeLocalEvent<ImperialLibraryScannerComponent, InteractUsingEvent>(OnScannerInteract);
        SubscribeLocalEvent<ImperialLibraryScannerComponent, BoundUIOpenedEvent>((uid, comp, _) => UpdateScannerUi((uid, comp)));
        SubscribeLocalEvent<ImperialLibraryScannerComponent, ImperialLibraryActionMessage>(OnScannerAction);

        SubscribeLocalEvent<ImperialBookBinderComponent, InteractUsingEvent>(OnBinderInteract);

        SubscribeLocalEvent<ImperialBarcodeScannerComponent, UseInHandEvent>(OnBarcodeUse);
        SubscribeLocalEvent<ImperialBarcodeScannerComponent, AfterInteractEvent>(OnBarcodeAfterInteract);

        SubscribeLocalEvent<ImperialRolledPosterComponent, AfterInteractEvent>(OnPosterAfterInteract);
        SubscribeLocalEvent<ImperialRolledPosterComponent, ImperialPosterPlaceDoAfterEvent>(OnPosterPlaced);
    }

    #region Книги

    /// <summary>book_data книги: своё название и автор либо имя предмета.</summary>
    public ImperialBookInfo? BookInfo(EntityUid book)
    {
        if (!_tag.HasTag(book, BookTag) || !TryComp<PaperComponent>(book, out var paper))
            return null;

        var comp = CompOrNull<ImperialLibraryBookComponent>(book);
        var title = string.IsNullOrWhiteSpace(comp?.Title) ? Name(book) : comp.Title;
        var author = string.IsNullOrWhiteSpace(comp?.Author) ? Loc.GetString("imperial-library-unknown-author") : comp.Author;
        return new ImperialBookInfo(title, author, paper.Content);
    }

    public EntityUid SpawnBook(EntityCoordinates coords, string title, string author, string content, string? name = null)
    {
        var book = Spawn(PrintedBook, coords);
        FillBook(book, title, author, content, name);
        return book;
    }

    private void FillBook(EntityUid book, string title, string author, string content, string? name = null)
    {
        var comp = EnsureComp<ImperialLibraryBookComponent>(book);
        comp.Title = title;
        comp.Author = author;
        Dirty(book, comp);
        _meta.SetEntityName(book, name ?? Loc.GetString("imperial-library-book-name", ("title", title)));
        if (TryComp<PaperComponent>(book, out var paper))
            _paper.SetContent((book, paper), content);
    }

    /// <summary>/obj/item/book/random: книга из архива, а если архив пуст — стишок про сломанную базу.</summary>
    private void OnBookMapInit(Entity<ImperialLibraryBookComponent> ent, ref MapInitEvent args)
    {
        if (!ent.Comp.Random)
            return;

        var category = ent.Comp.RandomCategory ?? _random.Pick(new[] { "Fiction", "Non-Fiction", "Religion", "Reference" });
        if (RandomBook(category) is { } book)
            FillBook(ent, book.Title, book.Author, book.Content);
        else
            FillBook(ent, Loc.GetString("imperial-library-strange-book"), "???", Loc.GetString("imperial-library-strange-book-text"));
    }

    /// <summary>bookcase/random: 2 книги ± случайность, у справочного — ещё и руководства.</summary>
    private void OnBookcaseMapInit(Entity<ImperialRandomBookcaseComponent> ent, ref MapInitEvent args)
    {
        if (!_container.TryGetContainer(ent, "storagebase", out var storage))
            return;

        var count = ent.Comp.Books + _random.Pick(new[] { -1, -1, 0, 1, 1 });
        var coords = Transform(ent).Coordinates;
        var manuals = ent.Comp.ManualChance > 0
            ? _proto.EnumeratePrototypes<EntityPrototype>().Where(p => !p.Abstract && !p.HideSpawnMenu && p.Parents?.Contains("BaseGuidebook") == true).ToList()
            : new List<EntityPrototype>();

        for (var i = 0; i < count; i++)
        {
            EntityUid book;
            if (manuals.Count > 0 && _random.Prob(ent.Comp.ManualChance))
            {
                book = Spawn(_random.Pick(manuals).ID, coords);
            }
            else if (RandomBook(ent.Comp.Category) is { } archived)
            {
                book = SpawnBook(coords, archived.Title, archived.Author, archived.Content);
            }
            else
            {
                continue;
            }

            if (!_container.Insert(book, storage))
                QueueDel(book);
        }
    }

    #endregion

    #region Консоль посетителя

    private void OnVisitorAction(Entity<ImperialLibraryVisitorConsoleComponent> ent, ref ImperialLibraryActionMessage args)
    {
        if (HandleSearch(ent.Comp.Search, args))
            UpdateVisitorUi(ent);
    }

    private void UpdateVisitorUi(Entity<ImperialLibraryVisitorConsoleComponent> ent)
    {
        _ui.SetUiState(ent.Owner, ImperialLibraryUiKey.Visitor, new ImperialLibraryVisitorUiState(SearchState(ent.Comp.Search)));
    }

    #endregion

    #region Консоль библиотекаря

    private void OnConsoleOpened(Entity<ImperialLibraryConsoleComponent> ent)
    {
        if (!ent.Comp.InventoryLoaded)
        {
            ent.Comp.InventoryLoaded = true;
            LoadNearbyBooks(ent);
        }
        UpdateConsoleUi(ent);
    }

    /// <summary>load_nearby_books(): книги рядом с консолью, в том числе в шкафах.</summary>
    private void LoadNearbyBooks(Entity<ImperialLibraryConsoleComponent> ent)
    {
        var origin = _transform.GetMapCoordinates(ent);
        var query = EntityQueryEnumerator<PaperComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var pos = _transform.GetMapCoordinates(uid);
            if (pos.MapId != origin.MapId || (pos.Position - origin.Position).Length() > InventoryRange)
                continue;
            if (BookInfo(uid) is { } info)
                ent.Comp.Inventory.Add(info);
        }
    }

    private void OnConsoleAction(Entity<ImperialLibraryConsoleComponent> ent, ref ImperialLibraryActionMessage args)
    {
        var comp = ent.Comp;
        if (HandleSearch(comp.Search, args))
        {
            UpdateConsoleUi(ent);
            return;
        }

        switch (args.Action)
        {
            case "set_screen":
                var screen = (ImperialLibraryScreen) Math.Clamp(args.Number, (int) ImperialLibraryScreen.Inventory, (int) ImperialLibraryScreen.Forbidden);
                if (screen != ImperialLibraryScreen.Forbidden || comp.Emagged && comp.CanSpawnLore)
                    comp.Screen = screen;
                break;
            case "inventory_remove":
                if (args.Number >= 0 && args.Number < comp.Inventory.Count)
                    comp.Inventory.RemoveAt(args.Number);
                break;
            case "switch_inventory_page":
                comp.InventoryPage = Math.Max(0, args.Number);
                break;
            case "set_checkout":
                var wanted = args.Text;
                comp.CheckingOut = comp.Inventory.FirstOrDefault(b => b.Title == wanted);
                break;
            case "checkout":
                if (comp.CheckingOut == null)
                    break;
                var loanTo = args.Text.Trim();
                if (loanTo.Length > MaxNameLength)
                    loanTo = loanTo.Substring(0, MaxNameLength);
                comp.Checkouts.Add(new ImperialBorrowBook
                {
                    Book = comp.CheckingOut,
                    LoanedTo = loanTo,
                    DueDate = _timing.CurTime + TimeSpan.FromMinutes(Math.Max(args.Number, 1)),
                });
                break;
            case "checkin":
                if (args.Number >= 0 && args.Number < comp.Checkouts.Count)
                    comp.Checkouts.RemoveAt(args.Number);
                break;
            case "switch_checkout_page":
                comp.CheckoutPage = Math.Max(0, args.Number);
                break;
            case "set_cache_title":
                if (GetScanner(ent) is { Comp.Cache: { } titleCache } titleScanner && args.Text.Trim() != string.Empty)
                    titleScanner.Comp.Cache = titleCache with { Title = Trim(args.Text) };
                break;
            case "set_cache_author":
                if (GetScanner(ent) is { Comp.Cache: { } authorCache } authorScanner && args.Text.Trim() != string.Empty)
                    authorScanner.Comp.Cache = authorCache with { Author = Trim(args.Text) };
                break;
            case "upload":
                UploadFromScanner(ent, args.Text, args.Actor);
                break;
            case "news_post":
                PostNews(ent);
                break;
            case "print_book":
                var id = args.Number;
                var printer = ent;
                AttemptPrint(ent, () => PrintBook(printer, id));
                break;
            case "print_poster":
                var poster = args.Text;
                if (IsPrintablePoster(poster))
                {
                    var posterAt = ent.Owner;
                    AttemptPrint(ent, () => PrintPoster(posterAt, poster));
                }
                break;
            case "print_bible":
                var bibleAt = ent.Owner;
                AttemptPrint(ent, () => Spawn(BibleProto, Transform(bibleAt).Coordinates));
                break;
            case "lore_spawn":
                if (comp.Emagged && comp.CanSpawnLore)
                    PrintForbiddenLore(ent, args.Actor);
                comp.Screen = ImperialLibraryScreen.Inventory;
                break;
            case "lore_deny":
                if (comp.Emagged && comp.CanSpawnLore)
                {
                    comp.CanSpawnLore = false;
                    _popup.PopupEntity(Loc.GetString("imperial-library-lore-deny"), args.Actor, args.Actor);
                }
                comp.Screen = ImperialLibraryScreen.Inventory;
                break;
        }

        UpdateConsoleUi(ent);
    }

    private static string Trim(string text)
    {
        text = text.Trim();
        return text.Length > 256 ? text.Substring(0, 256) : text;
    }

    private void Say(EntityUid source, string message)
    {
        _chat.TrySendInGameICMessage(source, message, InGameICChatType.Speak, hideChat: false);
    }

    /// <summary>get_scanner(): ближайший сканер книг.</summary>
    private Entity<ImperialLibraryScannerComponent>? GetScanner(EntityUid console)
    {
        var origin = _transform.GetMapCoordinates(console);
        var query = EntityQueryEnumerator<ImperialLibraryScannerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var scanner, out var xform))
        {
            var pos = _transform.GetMapCoordinates(uid, xform);
            if (pos.MapId == origin.MapId && (pos.Position - origin.Position).Length() <= ScannerRange)
                return (uid, scanner);
        }
        return null;
    }

    /// <summary>upload_from_scanner().</summary>
    private void UploadFromScanner(Entity<ImperialLibraryConsoleComponent> ent, string category, EntityUid user)
    {
        if (!ImperialLibrary.UploadCategories.Contains(category))
            category = "Fiction";

        if (GetScanner(ent) is not { } scanner)
        {
            Say(ent, Loc.GetString("imperial-library-no-scanner"));
            return;
        }
        if (scanner.Comp.Cache is not { } book)
        {
            Say(ent, Loc.GetString("imperial-library-no-cache"));
            return;
        }
        if (book.Title == string.Empty || book.Author == string.Empty || book.Content == string.Empty)
        {
            Say(ent, Loc.GetString("imperial-library-upload-incomplete"));
            return;
        }

        var ckey = TryComp<ActorComponent>(user, out var actor) ? actor.PlayerSession.Name : string.Empty;
        var entry = Upload(book, category, ckey);
        Log.Info($"{ToPrettyString(user)} загрузил в архив книгу «{book.Title}» ({book.Content.Length} знаков), id {entry.Id}");
        Say(ent, Loc.GetString("imperial-library-upload-done"));
    }

    /// <summary>news_post: книга уходит статьёй в канал книжного клуба.</summary>
    private void PostNews(Entity<ImperialLibraryConsoleComponent> ent)
    {
        if (_timing.CurTime < ent.Comp.NewsCooldownEnd)
        {
            Say(ent, Loc.GetString("imperial-library-news-wait"));
            return;
        }
        if (GetScanner(ent) is not { Comp.Cache: { } book })
        {
            Say(ent, Loc.GetString("imperial-library-no-scanner"));
            return;
        }

        if (_news.Channel(NewsChannel) == null)
            _news.CreateChannel(NewsChannel, Loc.GetString("imperial-library-news-author"), Loc.GetString("imperial-library-news-desc"), false);
        _news.SubmitArticle(NewsChannel, $"{book.Author}: {book.Title}", book.Content);
        Say(ent, Loc.GetString("imperial-library-news-done"));
        ent.Comp.NewsCooldownEnd = _timing.CurTime + NewsCooldown;
    }

    /// <summary>attempt_print(): раз в 6 секунд, книга выходит через 4.1 секунды.</summary>
    private void AttemptPrint(Entity<ImperialLibraryConsoleComponent> ent, Action print)
    {
        if (_timing.CurTime < ent.Comp.PrintCooldownEnd)
        {
            Say(ent, Loc.GetString("imperial-library-printer-busy"));
            return;
        }

        ent.Comp.PrintCooldownEnd = _timing.CurTime + PrinterCooldown;
        _audio.PlayPvs(PrinterSound, ent);
        ent.Comp.PendingPrints.Add((_timing.CurTime + PrintDelay, print));
    }

    private void PrintBook(Entity<ImperialLibraryConsoleComponent> ent, int id)
    {
        if (Archive.FirstOrDefault(b => b.Id == id && !b.Deleted) is not { } book)
        {
            Say(ent, Loc.GetString("imperial-library-print-error"));
            return;
        }

        SpawnBook(Transform(ent).Coordinates, book.Title, book.Author, book.Content);
        _popup.PopupEntity(Loc.GetString("imperial-library-printed", ("console", ent.Owner)), ent);
    }

    /// <summary>print_forbidden_lore(): кинжал культа и потерянные годы.</summary>
    private void PrintForbiddenLore(Entity<ImperialLibraryConsoleComponent> ent, EntityUid user)
    {
        ent.Comp.CanSpawnLore = false;
        Spawn(ForbiddenLore, Transform(ent).Coordinates);
        _popup.PopupEntity(Loc.GetString("imperial-library-lore-user"), user, user, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("imperial-library-lore-others", ("user", user)), user, Filter.PvsExcept(user), true, PopupType.MediumCaution);
    }

    private void OnConsoleEmagged(Entity<ImperialLibraryConsoleComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction) || ent.Comp.Emagged)
            return;
        ent.Comp.Emagged = true;
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("imperial-library-emagged"), ent, args.UserUid);
        UpdateConsoleUi(ent);
    }

    private void UpdateConsoleUi(Entity<ImperialLibraryConsoleComponent> ent)
    {
        var comp = ent.Comp;
        var now = _timing.CurTime;
        var state = new ImperialLibraryConsoleUiState
        {
            Screen = comp.Screen,
            DisplayLore = comp.Emagged && comp.CanSpawnLore,
        };

        var invPages = Math.Max(comp.Inventory.Count - 1, 0) / ImperialLibrary.InventoryPerPage;
        comp.InventoryPage = Math.Clamp(comp.InventoryPage, 0, invPages);
        state.InventoryPage = comp.InventoryPage;
        state.InventoryPageCount = invPages;
        for (var i = comp.InventoryPage * ImperialLibrary.InventoryPerPage; i < Math.Min(comp.Inventory.Count, (comp.InventoryPage + 1) * ImperialLibrary.InventoryPerPage); i++)
            state.Inventory.Add(new ImperialLibraryInventoryEntry { Index = i, Title = comp.Inventory[i].Title, Author = comp.Inventory[i].Author });
        state.InventoryTitles = comp.Inventory.Select(b => b.Title).Distinct().ToList();

        var outPages = Math.Max(comp.Checkouts.Count - 1, 0) / ImperialLibrary.CheckoutsPerPage;
        comp.CheckoutPage = Math.Clamp(comp.CheckoutPage, 0, outPages);
        state.CheckoutPage = comp.CheckoutPage;
        state.CheckoutPageCount = outPages;
        for (var i = comp.CheckoutPage * ImperialLibrary.CheckoutsPerPage; i < Math.Min(comp.Checkouts.Count, (comp.CheckoutPage + 1) * ImperialLibrary.CheckoutsPerPage); i++)
        {
            var loan = comp.Checkouts[i];
            var due = (float) Math.Max((loan.DueDate - now).TotalMinutes, 0);
            state.Checkouts.Add(new ImperialLibraryCheckoutEntry
            {
                Index = i,
                Title = loan.Book.Title,
                Author = loan.Book.Author,
                Borrower = loan.LoanedTo == string.Empty ? "—" : loan.LoanedTo,
                DueMinutes = MathF.Round(due, 1),
                Overdue = due <= 0,
            });
        }
        state.CheckoutTitle = comp.CheckingOut?.Title;

        if (comp.Screen == ImperialLibraryScreen.Archive)
            state.Search = SearchState(comp.Search);

        if (GetScanner(ent) is { } scanner)
        {
            state.HasScanner = true;
            if (scanner.Comp.Cache is { } cache)
            {
                state.HasCache = true;
                state.CacheTitle = cache.Title;
                state.CacheAuthor = cache.Author;
                state.CacheContent = cache.Content;
            }
        }
        state.NewsCooldown = (float) Math.Max((comp.NewsCooldownEnd - now).TotalSeconds, 0);

        _ui.SetUiState(ent.Owner, ImperialLibraryUiKey.Console, state);
    }

    #endregion

    #region Плакаты

    private bool IsPrintablePoster(string id)
    {
        return id.StartsWith(PrintablePosterPrefix) && _proto.TryIndex<EntityPrototype>(id, out var proto) && !proto.Abstract;
    }

    /// <summary>print_poster(): свёрнутый плакат выбранного вида.</summary>
    private void PrintPoster(EntityUid console, string poster)
    {
        var rolled = Spawn(RolledPoster, Transform(console).Coordinates);
        var comp = EnsureComp<ImperialRolledPosterComponent>(rolled);
        comp.Poster = poster;
        Dirty(rolled, comp);
        _meta.SetEntityName(rolled, Loc.GetString("imperial-library-poster-rolled-name", ("poster", _proto.Index<EntityPrototype>(poster).Name)));
    }

    /// <summary>Повесить плакат на стену: 2 секунды.</summary>
    private void OnPosterAfterInteract(Entity<ImperialRolledPosterComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } wall || !_tag.HasTag(wall, WallTag) || ent.Comp.Poster == null)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("imperial-library-poster-placing"), args.User, args.User);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.PosterAfterInteractDelay, new ImperialPosterPlaceDoAfterEvent(), ent, wall, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnPosterPlaced(Entity<ImperialRolledPosterComponent> ent, ref ImperialPosterPlaceDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } wall || TerminatingOrDeleted(wall) || ent.Comp.Poster is not { } poster)
            return;

        args.Handled = true;
        Spawn(poster, Transform(wall).Coordinates);
        _audio.PlayPvs(PosterSound, wall);
        QueueDel(ent);
    }

    #endregion

    #region Сканер книг

    private void OnScannerInteract(Entity<ImperialLibraryScannerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || BookInfo(args.Used) == null)
            return;
        args.Handled = true;

        var slot = _container.EnsureContainer<ContainerSlot>(ent, ImperialLibraryScannerComponent.ContainerId);
        var previous = slot.ContainedEntity;
        if (previous != null)
            _container.Remove(previous.Value, slot);
        if (!_container.Insert(args.Used, slot))
            return;
        if (previous != null)
            _hands.PickupOrDrop(args.User, previous.Value);

        _audio.PlayPvs(EjectSound, ent);
        UpdateScannerUi(ent);
    }

    private void OnScannerAction(Entity<ImperialLibraryScannerComponent> ent, ref ImperialLibraryActionMessage args)
    {
        var slot = _container.EnsureContainer<ContainerSlot>(ent, ImperialLibraryScannerComponent.ContainerId);
        switch (args.Action)
        {
            case "scan":
                if (slot.ContainedEntity is not { } book || BookInfo(book) is not { } info)
                    break;
                if (ent.Comp.Cache == info)
                {
                    Say(ent, Loc.GetString("imperial-library-scanner-cached"));
                    break;
                }
                ent.Comp.Cache = info;
                _audio.PlayPvs(ScanSound, ent);
                break;
            case "clear":
                ent.Comp.Cache = null;
                break;
            case "eject":
                if (slot.ContainedEntity is { } held)
                {
                    _container.Remove(held, slot);
                    _hands.PickupOrDrop(args.Actor, held);
                    _audio.PlayPvs(EjectSound, ent);
                }
                break;
        }
        UpdateScannerUi(ent);
    }

    private void UpdateScannerUi(Entity<ImperialLibraryScannerComponent> ent)
    {
        var slot = _container.EnsureContainer<ContainerSlot>(ent, ImperialLibraryScannerComponent.ContainerId);
        _ui.SetUiState(ent.Owner, ImperialLibraryUiKey.Scanner, new ImperialLibraryScannerUiState(
            slot.ContainedEntity != null, ent.Comp.Cache != null, ent.Comp.Cache?.Title ?? string.Empty, ent.Comp.Cache?.Author ?? string.Empty));
    }

    #endregion

    #region Переплётчик

    /// <summary>attackby(): ID-карта — автор, лист бумаги — переплести в книгу.</summary>
    private void OnBinderInteract(Entity<ImperialBookBinderComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<IdCardComponent>(args.Used, out var id))
        {
            args.Handled = true;
            ent.Comp.ScannedName = id.FullName ?? Loc.GetString("imperial-library-unknown-author");
            _popup.PopupEntity(Loc.GetString("imperial-library-binder-scanned"), ent, args.User);
            return;
        }

        if (!HasComp<PaperComponent>(args.Used) || _tag.HasTag(args.Used, BookTag))
            return;
        args.Handled = true;

        if (ent.Comp.BindAt != null)
        {
            _popup.PopupEntity(Loc.GetString("imperial-library-binder-busy"), ent, args.User);
            return;
        }

        // prebind_book(): без ID автор будет «неизвестным» — со второго раза.
        if (ent.Comp.ScannedName == null)
        {
            ent.Comp.ScannedName = Loc.GetString("imperial-library-unknown-author");
            Say(ent, Loc.GetString("imperial-library-binder-no-id"));
            return;
        }

        if (!_container.Insert(args.Used, _container.EnsureContainer<ContainerSlot>(ent, ImperialBookBinderComponent.ContainerId)))
            return;

        _popup.PopupEntity(Loc.GetString("imperial-library-binder-loaded", ("user", args.User)), ent);
        _audio.PlayPvs(PrinterSound, ent);
        ent.Comp.BindAt = _timing.CurTime + PrintDelay;
    }

    /// <summary>bind_book().</summary>
    private void Bind(Entity<ImperialBookBinderComponent> ent)
    {
        ent.Comp.BindAt = null;
        var slot = _container.EnsureContainer<ContainerSlot>(ent, ImperialBookBinderComponent.ContainerId);
        if (slot.ContainedEntity is not { } sheet)
            return;

        var content = CompOrNull<PaperComponent>(sheet)?.Content ?? string.Empty;
        var number = _random.Next(100, 1000);
        var title = Loc.GetString("imperial-library-print-job", ("number", number));
        SpawnBook(Transform(ent).Coordinates, title, ent.Comp.ScannedName ?? Loc.GetString("imperial-library-unknown-author"), content, title);
        _popup.PopupEntity(Loc.GetString("imperial-library-binder-done", ("binder", ent.Owner)), ent);
        ent.Comp.ScannedName = null;
        QueueDel(sheet);
    }

    #endregion

    #region Сканер штрихкодов

    /// <summary>attack_self(): смена режима — сдача, выдача, инвентарь.</summary>
    private void OnBarcodeUse(Entity<ImperialBarcodeScannerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (ent.Comp.Computer is not { } computer || TerminatingOrDeleted(computer))
        {
            _popup.PopupEntity(Loc.GetString("imperial-barcode-connect"), ent, args.User);
            return;
        }

        ent.Comp.Mode = ent.Comp.Mode switch
        {
            ImperialBarcodeMode.CheckIn => ImperialBarcodeMode.CheckOut,
            ImperialBarcodeMode.CheckOut => ImperialBarcodeMode.Inventory,
            _ => ImperialBarcodeMode.CheckIn,
        };
        _popup.PopupEntity(Loc.GetString($"imperial-barcode-mode-{ent.Comp.Mode.ToString().ToLowerInvariant()}"), ent, args.User);
        _audio.PlayPvs(ClickSound, ent, AudioParams.Default.WithVolume(-8));
    }

    private void OnBarcodeAfterInteract(Entity<ImperialBarcodeScannerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (HasComp<ImperialLibraryConsoleComponent>(target))
        {
            args.Handled = true;
            if (ent.Comp.Computer == target)
            {
                _popup.PopupEntity(Loc.GetString("imperial-barcode-already"), target, args.User);
                return;
            }
            ent.Comp.Computer = target;
            _popup.PopupEntity(Loc.GetString("imperial-barcode-connected"), target, args.User);
            return;
        }

        if (BookInfo(target) is not { } book)
            return;
        args.Handled = true;

        if (ent.Comp.Computer is not { } computer || !TryComp<ImperialLibraryConsoleComponent>(computer, out var console))
        {
            _popup.PopupEntity(Loc.GetString("imperial-barcode-not-connected"), ent, args.User);
            return;
        }

        switch (ent.Comp.Mode)
        {
            case ImperialBarcodeMode.CheckIn:
                var loan = console.Checkouts.FindIndex(c => c.Book == book);
                if (loan < 0)
                {
                    _popup.PopupEntity(Loc.GetString("imperial-barcode-not-out"), ent, args.User);
                    return;
                }
                console.Checkouts.RemoveAt(loan);
                _popup.PopupEntity(Loc.GetString("imperial-barcode-checked-in"), ent, args.User);
                break;
            case ImperialBarcodeMode.CheckOut:
                if (console.Checkouts.Any(c => c.Book == book))
                {
                    _popup.PopupEntity(Loc.GetString("imperial-barcode-already-out"), ent, args.User);
                    return;
                }
                if (!console.Inventory.Contains(book))
                {
                    _popup.PopupEntity(Loc.GetString("imperial-barcode-not-inventory"), ent, args.User);
                    return;
                }
                console.CheckingOut = book;
                _popup.PopupEntity(Loc.GetString("imperial-barcode-set-checkout"), ent, args.User);
                break;
            case ImperialBarcodeMode.Inventory:
                console.Inventory.Add(book);
                _popup.PopupEntity(Loc.GetString("imperial-barcode-added"), ent, args.User);
                break;
        }

        _audio.PlayPvs(BeepSound, ent, AudioParams.Default.WithVolume(-6));
        UpdateConsoleUi((computer, console));
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var consoles = EntityQueryEnumerator<ImperialLibraryConsoleComponent>();
        while (consoles.MoveNext(out _, out var console))
        {
            if (console.PendingPrints.Count == 0)
                continue;
            foreach (var pending in console.PendingPrints.Where(p => p.At <= now).ToList())
            {
                console.PendingPrints.Remove(pending);
                pending.Print();
            }
        }

        var binders = EntityQueryEnumerator<ImperialBookBinderComponent>();
        while (binders.MoveNext(out var uid, out var binder))
        {
            if (binder.BindAt is { } at && at <= now)
                Bind((uid, binder));
        }
    }
}
