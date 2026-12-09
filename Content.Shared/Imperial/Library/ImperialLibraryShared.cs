using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Library;

/// <summary>/datum/book_info: название и автор книги; текст — в PaperComponent.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ImperialLibraryBookComponent : Component
{
    [DataField, AutoNetworkedField]
    public string Title = string.Empty;

    [DataField, AutoNetworkedField]
    public string Author = string.Empty;

    /// <summary>/obj/item/book/random: при появлении берётся случайная книга архива этой категории (null — любой).</summary>
    [DataField]
    public string? RandomCategory;

    [DataField]
    public bool Random;
}

public static class ImperialLibrary
{
    public const string Any = "Any";

    /// <summary>SSlibrary.search_categories / upload_categories.</summary>
    public static readonly string[] UploadCategories = { "Fiction", "Non-Fiction", "Adult", "Reference", "Religion" };

    public static readonly string[] SearchCategories = { Any, "Fiction", "Non-Fiction", "Adult", "Reference", "Religion" };

    /// <summary>BOOKS_PER_PAGE, INVENTORY_PER_PAGE, CHECKOUTS_PER_PAGE.</summary>
    public const int BooksPerPage = 15;
    public const int InventoryPerPage = 10;
    public const int CheckoutsPerPage = 10;
}

[Serializable, NetSerializable]
public enum ImperialLibraryUiKey : byte
{
    Visitor,
    Console,
    Scanner,
}

/// <summary>Экраны консоли: LIBRARY_INVENTORY .. LIBRARY_TOP_SNEAKY.</summary>
[Serializable, NetSerializable]
public enum ImperialLibraryScreen : byte
{
    Inventory = 1,
    Checkout,
    Archive,
    Upload,
    Print,
    Forbidden,
}

[Serializable, NetSerializable]
public sealed class ImperialLibraryBookEntry
{
    public int Id;
    public string Title = string.Empty;
    public string Author = string.Empty;
    public string Category = string.Empty;
}

[Serializable, NetSerializable]
public sealed class ImperialLibraryInventoryEntry
{
    public int Index;
    public string Title = string.Empty;
    public string Author = string.Empty;
}

[Serializable, NetSerializable]
public sealed class ImperialLibraryCheckoutEntry
{
    public int Index;
    public string Title = string.Empty;
    public string Author = string.Empty;
    public string Borrower = string.Empty;
    public float DueMinutes;
    public bool Overdue;
}

/// <summary>Поиск по архиву: libraryconsole ui_data.</summary>
[Serializable, NetSerializable]
public sealed class ImperialLibrarySearchState
{
    public string Title = string.Empty;
    public string Author = string.Empty;
    public string Category = ImperialLibrary.Any;
    public int? BookId;
    public int Page;
    public int PageCount;
    public List<ImperialLibraryBookEntry> Results = new();
}

[Serializable, NetSerializable]
public sealed class ImperialLibraryVisitorUiState(ImperialLibrarySearchState search) : BoundUserInterfaceState
{
    public readonly ImperialLibrarySearchState Search = search;
}

[Serializable, NetSerializable]
public sealed class ImperialLibraryConsoleUiState : BoundUserInterfaceState
{
    public ImperialLibraryScreen Screen = ImperialLibraryScreen.Inventory;
    public bool DisplayLore;

    public List<ImperialLibraryInventoryEntry> Inventory = new();
    public int InventoryPage;
    public int InventoryPageCount;

    public List<ImperialLibraryCheckoutEntry> Checkouts = new();
    public int CheckoutPage;
    public int CheckoutPageCount;
    public string? CheckoutTitle;
    public List<string> InventoryTitles = new();

    public ImperialLibrarySearchState Search = new();

    public bool HasScanner;
    public bool HasCache;
    public string CacheTitle = string.Empty;
    public string CacheAuthor = string.Empty;
    public string CacheContent = string.Empty;
    public float NewsCooldown;
}

[Serializable, NetSerializable]
public sealed class ImperialLibraryScannerUiState(bool hasBook, bool hasCache, string title, string author) : BoundUserInterfaceState
{
    public readonly bool HasBook = hasBook;
    public readonly bool HasCache = hasCache;
    public readonly string Title = title;
    public readonly string Author = author;
}

/// <summary>ui_act библиотечных машин: действие и параметры.</summary>
[Serializable, NetSerializable]
public sealed class ImperialLibraryActionMessage(string action, string text = "", string text2 = "", int number = 0) : BoundUserInterfaceMessage
{
    public readonly string Action = action;
    public readonly string Text = text;
    public readonly string Text2 = text2;
    public readonly int Number = number;
}

/// <summary>/obj/item/poster: свёрнутый плакат, вешается на стену.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ImperialRolledPosterComponent : Component
{
    [DataField, AutoNetworkedField]
    public string? Poster;

    [DataField]
    public TimeSpan PosterAfterInteractDelay = TimeSpan.FromSeconds(2);
}

[Serializable, NetSerializable]
public sealed partial class ImperialPosterPlaceDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;
