using System.Linq;
using System.Numerics;
using Content.Client.Imperial.UI;
using Content.Shared.Imperial.Library;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.Imperial.Library;

/// <summary>Общие части окон библиотеки: поиск по архиву и страницы.</summary>
public static class ImperialLibraryUiParts
{
    public static string CategoryName(string category) => Loc.GetString($"imperial-library-category-{category.ToLowerInvariant()}");

    /// <summary>LibraryVisitor.tsx: поля поиска, категории, результаты и страницы.</summary>
    public static Control Search(ImperialLibrarySearchState s, Action<string, string, string, int> act, Action<int>? print)
    {
        var box = Tgui.VBox(4);

        var title = new LineEdit { Text = s.Title, PlaceHolder = Loc.GetString("imperial-library-search-title"), HorizontalExpand = true };
        var author = new LineEdit { Text = s.Author, PlaceHolder = Loc.GetString("imperial-library-search-author"), HorizontalExpand = true };
        var id = new LineEdit { Text = s.BookId?.ToString() ?? string.Empty, PlaceHolder = "ID", MinWidth = 60 };
        id.OnTextEntered += args => act("set_search_id", args.Text, string.Empty, 0);
        var category = new OptionButton();
        for (var i = 0; i < ImperialLibrary.SearchCategories.Length; i++)
        {
            category.AddItem(CategoryName(ImperialLibrary.SearchCategories[i]), i);
            if (ImperialLibrary.SearchCategories[i] == s.Category)
                category.SelectId(i);
        }
        category.OnItemSelected += args =>
        {
            category.SelectId(args.Id);
            act("set_search_category", ImperialLibrary.SearchCategories[args.Id], string.Empty, 0);
        };

        box.AddChild(Tgui.HBox(4, title, author, id, category));
        box.AddChild(Tgui.HBox(4,
            Tgui.Button(Loc.GetString("imperial-library-search"), () => act("search", title.Text, author.Text, 0), Tgui.Green, icon: "search"),
            Tgui.Button(Loc.GetString("imperial-library-clear"), () => act("clear_data", string.Empty, string.Empty, 0))));

        if (s.Results.Count == 0)
            box.AddChild(Tgui.Text(Loc.GetString("imperial-library-nothing-found"), Tgui.Label, italic: true));

        foreach (var book in s.Results)
        {
            var bookId = book.Id;
            var name = Tgui.Text($"#{book.Id}  {book.Title}", bold: true);
            name.HorizontalExpand = true;
            name.ClipText = true;
            var row = Tgui.HBox(6, name, Tgui.Text(book.Author, Tgui.Label), Tgui.Text(CategoryName(book.Category), Tgui.Label));
            if (print != null)
                row.AddChild(Tgui.Button(Loc.GetString("imperial-library-print"), () => print(bookId), icon: "print"));
            box.AddChild(row);
        }

        box.AddChild(Pages(s.Page, s.PageCount, page => act("switch_page", string.Empty, string.Empty, page)));
        return box;
    }

    public static Control Pages(int page, int pageCount, Action<int> go)
    {
        return Tgui.HBox(4,
            Tgui.Button("«", () => go(page - 1), disabled: page <= 0),
            Tgui.Text(Loc.GetString("imperial-library-page", ("page", page + 1), ("count", pageCount + 1)), Tgui.Label),
            Tgui.Button("»", () => go(page + 1), disabled: page >= pageCount));
    }
}

/// <summary>Консоль посетителя библиотеки.</summary>
public sealed class ImperialLibraryVisitorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DefaultWindow? _window;
    private BoxContainer? _root;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = Loc.GetString("imperial-library-visitor-title");
        _window.SetSize = new Vector2(640, 520);
        _root = Tgui.VBox(6);
        _root.Margin = new Thickness(6);
        _window.Contents.AddChild(Tgui.Window(_root));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not ImperialLibraryVisitorUiState s || _root == null)
            return;
        _root.RemoveAllChildren();
        _root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-library-archive"), null,
            ImperialLibraryUiParts.Search(s.Search, (a, t, t2, n) => SendMessage(new ImperialLibraryActionMessage(a, t, t2, n)), null)));
    }
}

/// <summary>LibraryConsole.tsx: инвентарь, выдача, архив, загрузка, печать, «запретное знание».</summary>
public sealed class ImperialLibraryConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DefaultWindow? _window;
    private BoxContainer? _root;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = Loc.GetString("imperial-library-console-title");
        _window.SetSize = new Vector2(700, 600);
        _root = Tgui.VBox(6);
        _root.Margin = new Thickness(6);
        _window.Contents.AddChild(Tgui.Window(_root));
    }

    private void Act(string action, string text = "", string text2 = "", int number = 0) =>
        SendMessage(new ImperialLibraryActionMessage(action, text, text2, number));

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not ImperialLibraryConsoleUiState s || _root == null)
            return;
        _root.RemoveAllChildren();

        var tabs = Tgui.HBox(2);
        foreach (var screen in Enum.GetValues<ImperialLibraryScreen>())
        {
            if (screen == ImperialLibraryScreen.Forbidden && !s.DisplayLore)
                continue;
            var target = screen;
            tabs.AddChild(Tgui.Button(Loc.GetString($"imperial-library-screen-{screen.ToString().ToLowerInvariant()}"),
                () => Act("set_screen", number: (int) target), s.Screen == screen ? Tgui.Good : null,
                fluid: true));
        }
        _root.AddChild(tabs);

        _root.AddChild(s.Screen switch
        {
            ImperialLibraryScreen.Inventory => Inventory(s),
            ImperialLibraryScreen.Checkout => Checkout(s),
            ImperialLibraryScreen.Archive => Tgui.MakeSection(Loc.GetString("imperial-library-archive"), null,
                ImperialLibraryUiParts.Search(s.Search, (a, t, t2, n) => Act(a, t, t2, n), id => Act("print_book", number: id))),
            ImperialLibraryScreen.Upload => Upload(s),
            ImperialLibraryScreen.Print => Print(),
            _ => Forbidden(),
        });
    }

    private Control Inventory(ImperialLibraryConsoleUiState s)
    {
        var box = Tgui.VBox(3);
        if (s.Inventory.Count == 0)
            box.AddChild(Tgui.Text(Loc.GetString("imperial-library-inventory-empty"), Tgui.Label, italic: true));
        foreach (var book in s.Inventory)
        {
            var index = book.Index;
            var name = Tgui.Text(book.Title, bold: true);
            name.HorizontalExpand = true;
            name.ClipText = true;
            box.AddChild(Tgui.HBox(6, name, Tgui.Text(book.Author, Tgui.Label),
                Tgui.Button("✕", () => Act("inventory_remove", number: index), Tgui.Bad)));
        }
        box.AddChild(ImperialLibraryUiParts.Pages(s.InventoryPage, s.InventoryPageCount, p => Act("switch_inventory_page", number: p)));
        return Tgui.MakeSection(Loc.GetString("imperial-library-screen-inventory"), null, box);
    }

    private Control Checkout(ImperialLibraryConsoleUiState s)
    {
        var box = Tgui.VBox(4);

        // Новая выдача: книга из инвентаря, кому и на сколько минут.
        var book = new OptionButton { HorizontalExpand = true };
        book.AddItem(Loc.GetString("imperial-library-checkout-pick"), 0);
        for (var i = 0; i < s.InventoryTitles.Count; i++)
        {
            book.AddItem(s.InventoryTitles[i], i + 1);
            if (s.InventoryTitles[i] == s.CheckoutTitle)
                book.SelectId(i + 1);
        }
        book.OnItemSelected += args =>
        {
            book.SelectId(args.Id);
            if (args.Id > 0)
                Act("set_checkout", s.InventoryTitles[args.Id - 1]);
        };
        var loanTo = new LineEdit { PlaceHolder = Loc.GetString("imperial-library-checkout-to"), HorizontalExpand = true };
        var minutes = new LineEdit { Text = "15", MinWidth = 50 };
        box.AddChild(Tgui.HBox(4, book));
        box.AddChild(Tgui.HBox(4, loanTo, minutes, Tgui.Text(Loc.GetString("imperial-library-minutes"), Tgui.Label),
            Tgui.Button(Loc.GetString("imperial-library-checkout"), () =>
            {
                if (int.TryParse(minutes.Text, out var time))
                    Act("checkout", loanTo.Text, number: time);
            }, Tgui.Green, disabled: s.CheckoutTitle == null)));

        foreach (var loan in s.Checkouts)
        {
            var index = loan.Index;
            var name = Tgui.Text($"{loan.Title} — {loan.Borrower}", bold: true);
            name.HorizontalExpand = true;
            name.ClipText = true;
            var due = loan.Overdue
                ? Tgui.Text(Loc.GetString("imperial-library-overdue"), Tgui.Bad, bold: true)
                : Tgui.Text(Loc.GetString("imperial-library-due", ("minutes", loan.DueMinutes)), Tgui.Label);
            box.AddChild(Tgui.HBox(6, name, due, Tgui.Button(Loc.GetString("imperial-library-checkin"), () => Act("checkin", number: index))));
        }
        box.AddChild(ImperialLibraryUiParts.Pages(s.CheckoutPage, s.CheckoutPageCount, p => Act("switch_checkout_page", number: p)));
        return Tgui.MakeSection(Loc.GetString("imperial-library-screen-checkout"), null, box);
    }

    private Control Upload(ImperialLibraryConsoleUiState s)
    {
        var box = Tgui.VBox(4);
        if (!s.HasScanner)
        {
            box.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-library-no-scanner-ui"), Tgui.Bad));
            return Tgui.MakeSection(Loc.GetString("imperial-library-screen-upload"), null, box);
        }
        if (!s.HasCache)
        {
            box.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-library-no-cache-ui"), Tgui.Average));
            return Tgui.MakeSection(Loc.GetString("imperial-library-screen-upload"), null, box);
        }

        var title = new LineEdit { Text = s.CacheTitle, HorizontalExpand = true };
        title.OnTextEntered += args => Act("set_cache_title", args.Text);
        var author = new LineEdit { Text = s.CacheAuthor, HorizontalExpand = true };
        author.OnTextEntered += args => Act("set_cache_author", args.Text);
        box.AddChild(Tgui.HBox(4, Tgui.Text(Loc.GetString("imperial-library-cache-title"), Tgui.Label), title,
            Tgui.Button("✓", () => Act("set_cache_title", title.Text))));
        box.AddChild(Tgui.HBox(4, Tgui.Text(Loc.GetString("imperial-library-cache-author"), Tgui.Label), author,
            Tgui.Button("✓", () => Act("set_cache_author", author.Text))));

        var preview = s.CacheContent.Length > 600 ? s.CacheContent.Substring(0, 600) + "…" : s.CacheContent;
        box.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(preview), Tgui.Label));

        var category = new OptionButton();
        for (var i = 0; i < ImperialLibrary.UploadCategories.Length; i++)
            category.AddItem(ImperialLibraryUiParts.CategoryName(ImperialLibrary.UploadCategories[i]), i);
        category.OnItemSelected += args => category.SelectId(args.Id);
        box.AddChild(Tgui.HBox(4, category,
            Tgui.Button(Loc.GetString("imperial-library-upload"), () => Act("upload", ImperialLibrary.UploadCategories[category.SelectedId]), Tgui.Green, icon: "upload"),
            Tgui.Button(s.NewsCooldown > 0
                    ? Loc.GetString("imperial-library-news-cooldown", ("seconds", (int) Math.Ceiling(s.NewsCooldown)))
                    : Loc.GetString("imperial-library-news"),
                () => Act("news_post"), disabled: s.NewsCooldown > 0)));
        return Tgui.MakeSection(Loc.GetString("imperial-library-screen-upload"), null, box);
    }

    private Control Print()
    {
        var box = Tgui.VBox(4);
        box.AddChild(Tgui.Text(Loc.GetString("imperial-library-print-hint"), Tgui.Label));
        box.AddChild(Tgui.Button(Loc.GetString("imperial-library-print-bible"), () => Act("print_bible"), icon: "print"));

        // printable_posters: официальные плакаты, свёрнутыми.
        box.AddChild(Tgui.Text(Loc.GetString("imperial-library-posters"), Tgui.Label, bold: true));
        var posters = IoCManager.Resolve<IPrototypeManager>().EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract && p.ID.StartsWith("PosterLegit"))
            .OrderBy(p => p.Name)
            .ToList();
        var poster = new OptionButton { HorizontalExpand = true };
        for (var i = 0; i < posters.Count; i++)
            poster.AddItem(posters[i].Name, i);
        poster.OnItemSelected += args => poster.SelectId(args.Id);
        box.AddChild(Tgui.HBox(4, poster,
            Tgui.Button(Loc.GetString("imperial-library-print-poster"), () =>
            {
                if (posters.Count > 0)
                    Act("print_poster", posters[poster.SelectedId].ID);
            }, icon: "print", disabled: posters.Count == 0)));
        return Tgui.MakeSection(Loc.GetString("imperial-library-screen-print"), null, box);
    }

    private Control Forbidden()
    {
        var box = Tgui.VBox(6);
        box.AddChild(Tgui.Paragraph(Loc.GetString("imperial-library-lore-text"), Tgui.Bad));
        box.AddChild(Tgui.HBox(4,
            Tgui.Button(Loc.GetString("imperial-library-lore-accept"), () => Act("lore_spawn"), Tgui.Bad),
            Tgui.Button(Loc.GetString("imperial-library-lore-decline"), () => Act("lore_deny"))));
        return Tgui.MakeSection(Loc.GetString("imperial-library-screen-forbidden"), null, box);
    }
}

/// <summary>LibraryScanner.tsx.</summary>
public sealed class ImperialLibraryScannerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DefaultWindow? _window;
    private BoxContainer? _root;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = Loc.GetString("imperial-library-scanner-title");
        _window.SetSize = new Vector2(380, 200);
        _root = Tgui.VBox(6);
        _root.Margin = new Thickness(6);
        _window.Contents.AddChild(Tgui.Window(_root));
    }

    private void Act(string action) => SendMessage(new ImperialLibraryActionMessage(action));

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not ImperialLibraryScannerUiState s || _root == null)
            return;
        _root.RemoveAllChildren();

        var box = Tgui.VBox(4);
        box.AddChild(s.HasCache
            ? Tgui.Text(Loc.GetString("imperial-library-scanner-cache", ("title", s.Title), ("author", s.Author)))
            : Tgui.Text(Loc.GetString("imperial-library-scanner-empty-cache"), Tgui.Label, italic: true));
        box.AddChild(Tgui.HBox(4,
            Tgui.Button(Loc.GetString("imperial-library-scanner-scan"), () => Act("scan"), Tgui.Green, disabled: !s.HasBook),
            Tgui.Button(Loc.GetString("imperial-library-scanner-clear"), () => Act("clear"), disabled: !s.HasCache),
            Tgui.Button(Loc.GetString("imperial-library-scanner-eject"), () => Act("eject"), disabled: !s.HasBook)));
        if (!s.HasBook)
            box.AddChild(Tgui.Text(Loc.GetString("imperial-library-scanner-no-book"), Tgui.Label));
        _root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-library-scanner-title"), null, box));
    }
}
