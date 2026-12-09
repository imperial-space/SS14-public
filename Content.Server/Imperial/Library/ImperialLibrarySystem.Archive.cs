using System.Linq;
using System.Text.Json;
using Content.Shared.Imperial.Library;
using Robust.Shared.ContentPack;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server.Imperial.Library;

/// <summary>Строка таблицы library TG.</summary>
public sealed class ImperialArchivedBook
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Ckey { get; set; } = string.Empty;
    public string Date { get; set; } = string.Empty;
    public int Round { get; set; }
    public bool Deleted { get; set; }
}

public sealed partial class ImperialLibrarySystem
{
    [Dependency] private readonly IResourceManager _resources = default!;

    private static readonly ResPath ArchivePath = new("/imperial_library.json");
    private List<ImperialArchivedBook>? _archive;

    public List<ImperialArchivedBook> Archive => _archive ??= LoadArchive();

    private List<ImperialArchivedBook> LoadArchive()
    {
        try
        {
            if (!_resources.UserData.Exists(ArchivePath))
                return new List<ImperialArchivedBook>();
            using var reader = _resources.UserData.OpenText(ArchivePath);
            return JsonSerializer.Deserialize<List<ImperialArchivedBook>>(reader.ReadToEnd()) ?? new List<ImperialArchivedBook>();
        }
        catch (Exception e)
        {
            Log.Error($"Не удалось прочитать архив библиотеки: {e.Message}");
            return new List<ImperialArchivedBook>();
        }
    }

    public void SaveArchive()
    {
        try
        {
            using var writer = _resources.UserData.OpenWriteText(ArchivePath);
            writer.Write(JsonSerializer.Serialize(Archive));
        }
        catch (Exception e)
        {
            Log.Error($"Не удалось сохранить архив библиотеки: {e.Message}");
        }
    }

    /// <summary>INSERT INTO library.</summary>
    public ImperialArchivedBook Upload(ImperialBookInfo book, string category, string ckey)
    {
        var entry = new ImperialArchivedBook
        {
            Id = Archive.Count == 0 ? 1 : Archive.Max(b => b.Id) + 1,
            Title = book.Title,
            Author = book.Author,
            Content = book.Content,
            Category = category,
            Ckey = ckey,
            Date = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm"),
            Round = _ticker.RoundId,
        };
        Archive.Add(entry);
        SaveArchive();
        return entry;
    }

    /// <summary>update_page_contents(): поиск без учёта регистра, новые сверху.</summary>
    private IEnumerable<ImperialArchivedBook> Query(ImperialLibrarySearch search)
    {
        return Archive.Where(b => !b.Deleted
                                  && b.Author.Contains(search.Author, StringComparison.OrdinalIgnoreCase)
                                  && b.Title.Contains(search.Title, StringComparison.OrdinalIgnoreCase)
                                  && (search.Category == ImperialLibrary.Any || b.Category == search.Category)
                                  && (search.BookId == null || b.Id.ToString().Contains(search.BookId.Value.ToString())))
            .OrderByDescending(b => b.Id);
    }

    private ImperialLibrarySearchState SearchState(ImperialLibrarySearch search)
    {
        var found = Query(search).ToList();
        var pageCount = Math.Max(found.Count - 1, 0) / ImperialLibrary.BooksPerPage;
        search.Page = Math.Clamp(search.Page, 0, pageCount);
        return new ImperialLibrarySearchState
        {
            Title = search.Title,
            Author = search.Author,
            Category = search.Category,
            BookId = search.BookId,
            Page = search.Page,
            PageCount = pageCount,
            Results = found.Skip(search.Page * ImperialLibrary.BooksPerPage).Take(ImperialLibrary.BooksPerPage)
                .Select(b => new ImperialLibraryBookEntry { Id = b.Id, Title = b.Title, Author = b.Author, Category = b.Category })
                .ToList(),
        };
    }

    /// <summary>Общие действия поиска для обеих консолей. true — действие обработано.</summary>
    private bool HandleSearch(ImperialLibrarySearch search, ImperialLibraryActionMessage msg)
    {
        switch (msg.Action)
        {
            case "set_search_id":
                search.BookId = int.TryParse(msg.Text, out var id) ? id : null;
                return true;
            case "set_search_title":
                search.Title = msg.Text.Trim();
                return true;
            case "set_search_author":
                search.Author = msg.Text.Trim();
                return true;
            case "set_search_category":
                search.Category = ImperialLibrary.SearchCategories.Contains(msg.Text) ? msg.Text : ImperialLibrary.Any;
                return true;
            case "search":
                search.Title = msg.Text.Trim();
                search.Author = msg.Text2.Trim();
                search.Page = 0;
                return true;
            case "switch_page":
                search.Page = Math.Max(0, msg.Number);
                return true;
            case "clear_data":
                search.Title = string.Empty;
                search.Author = string.Empty;
                search.Category = ImperialLibrary.Any;
                search.BookId = null;
                search.Page = 0;
                return true;
        }
        return false;
    }

    /// <summary>create_random_books(): книги архива случайной (или заданной) категории.</summary>
    public ImperialArchivedBook? RandomBook(string? category)
    {
        var books = Archive.Where(b => !b.Deleted && (category == null || b.Category == category)).ToList();
        return books.Count == 0 ? null : _random.Pick(books);
    }

    public bool SetDeleted(int id, bool deleted)
    {
        if (Archive.FirstOrDefault(b => b.Id == id) is not { } book)
            return false;
        book.Deleted = deleted;
        SaveArchive();
        return true;
    }
}
