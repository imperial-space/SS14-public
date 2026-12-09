using Content.Shared.Imperial.Library;

namespace Content.Server.Imperial.Library;

/// <summary>/datum/book_info: копия книги для инвентаря, выдачи и кеша сканера.</summary>
public sealed record ImperialBookInfo(string Title, string Author, string Content);

/// <summary>/datum/borrowbook.</summary>
public sealed class ImperialBorrowBook
{
    public ImperialBookInfo Book = default!;
    public string LoanedTo = string.Empty;
    public TimeSpan DueDate;
}

/// <summary>Параметры поиска по архиву у консоли.</summary>
public sealed class ImperialLibrarySearch
{
    public string Title = string.Empty;
    public string Author = string.Empty;
    public string Category = ImperialLibrary.Any;
    public int? BookId;
    public int Page;
}

/// <summary>/obj/machinery/computer/libraryconsole: консоль посетителя, только поиск.</summary>
[RegisterComponent]
public sealed partial class ImperialLibraryVisitorConsoleComponent : Component
{
    [ViewVariables]
    public ImperialLibrarySearch Search = new();
}

/// <summary>/obj/machinery/computer/libraryconsole/bookmanagement.</summary>
[RegisterComponent]
public sealed partial class ImperialLibraryConsoleComponent : Component
{
    [ViewVariables]
    public ImperialLibrarySearch Search = new();

    [ViewVariables]
    public ImperialLibraryScreen Screen = ImperialLibraryScreen.Inventory;

    [ViewVariables]
    public List<ImperialBookInfo> Inventory = new();

    [ViewVariables]
    public int InventoryPage;

    [ViewVariables]
    public List<ImperialBorrowBook> Checkouts = new();

    [ViewVariables]
    public int CheckoutPage;

    [ViewVariables]
    public ImperialBookInfo? CheckingOut;

    /// <summary>can_spawn_lore после эмага.</summary>
    [ViewVariables]
    public bool Emagged;

    [ViewVariables]
    public bool CanSpawnLore = true;

    /// <summary>dynamic_inv_load: книги вокруг попадают в инвентарь при первом открытии.</summary>
    [ViewVariables]
    public bool InventoryLoaded;

    [ViewVariables]
    public TimeSpan PrintCooldownEnd;

    [ViewVariables]
    public TimeSpan NewsCooldownEnd;

    /// <summary>Печать через 4.1 секунды (addtimer).</summary>
    [ViewVariables]
    public List<(TimeSpan At, Action Print)> PendingPrints = new();
}

/// <summary>/obj/machinery/libraryscanner.</summary>
[RegisterComponent]
public sealed partial class ImperialLibraryScannerComponent : Component
{
    public const string ContainerId = "book";

    [ViewVariables]
    public ImperialBookInfo? Cache;
}

/// <summary>/obj/machinery/bookbinder.</summary>
[RegisterComponent]
public sealed partial class ImperialBookBinderComponent : Component
{
    public const string ContainerId = "paper";

    [ViewVariables]
    public string? ScannedName;

    [ViewVariables]
    public TimeSpan? BindAt;
}

public enum ImperialBarcodeMode : byte
{
    CheckIn,
    CheckOut,
    Inventory,
}

/// <summary>/obj/item/barcodescanner.</summary>
[RegisterComponent]
public sealed partial class ImperialBarcodeScannerComponent : Component
{
    [ViewVariables]
    public EntityUid? Computer;

    [ViewVariables]
    public ImperialBarcodeMode Mode = ImperialBarcodeMode.CheckIn;
}

/// <summary>/obj/structure/bookcase/random: шкаф наполняется книгами архива.</summary>
[RegisterComponent]
public sealed partial class ImperialRandomBookcaseComponent : Component
{
    /// <summary>random_category: null — любая.</summary>
    [DataField]
    public string? Category;

    /// <summary>books_to_load (плюс pick(-1,-1,0,1,1)).</summary>
    [DataField]
    public int Books = 2;

    /// <summary>bookcase/random/reference: шанс справочника вместо архивной книги.</summary>
    [DataField]
    public float ManualChance;
}
