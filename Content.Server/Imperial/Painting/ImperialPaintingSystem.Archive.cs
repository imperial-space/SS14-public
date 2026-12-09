using System.Linq;
using System.Text.Json;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Shared.Imperial.Painting;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server.Imperial.Painting;

/// <summary>/datum/painting: запись архива.</summary>
public sealed class ImperialArchivedPainting
{
    public string Md5 { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string CreatorKey { get; set; } = string.Empty;
    public string CreatorName { get; set; } = string.Empty;
    public string CreationDate { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = new();
    public string PatronKey { get; set; } = string.Empty;
    public string PatronName { get; set; } = string.Empty;
    public string FrameType { get; set; } = "simple";
    public int CreditValue { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string Medium { get; set; } = string.Empty;
    /// <summary>Пиксели «rrggbb» подряд, построчно сверху вниз.</summary>
    public string Data { get; set; } = string.Empty;
}

public sealed partial class ImperialPaintingSystem
{
    [Dependency] private readonly IComponentFactory _factory = default!;
    [Dependency] private readonly IResourceManager _resources = default!;
    [Dependency] private readonly IRobustRandom _random = default!;

    private static readonly ResPath ArchivePath = new("/imperial_paintings.json");

    private List<ImperialArchivedPainting>? _archive;

    private void InitializeArchive()
    {
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
    }

    public List<ImperialArchivedPainting> Archive => _archive ??= LoadArchive();

    private List<ImperialArchivedPainting> LoadArchive()
    {
        try
        {
            if (!_resources.UserData.Exists(ArchivePath))
                return new List<ImperialArchivedPainting>();
            using var reader = _resources.UserData.OpenText(ArchivePath);
            return JsonSerializer.Deserialize<List<ImperialArchivedPainting>>(reader.ReadToEnd()) ?? new List<ImperialArchivedPainting>();
        }
        catch (Exception e)
        {
            Log.Error($"Не удалось прочитать архив картин: {e.Message}");
            return new List<ImperialArchivedPainting>();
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
            Log.Error($"Не удалось сохранить архив картин: {e.Message}");
        }
    }

    /// <summary>load_persistent(): в начале смены рамка с persistence_id получает случайную картину со своим тегом.</summary>
    private void OnFrameMapInit(Entity<ImperialPaintingFrameComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.PersistenceId is not { } tag)
            return;

        var candidates = Archive.Where(p => p.Tags.Contains(tag)).ToList();
        if (candidates.Count == 0)
            return;

        var painting = _random.Pick(candidates);
        if (SpawnCanvas(painting, Transform(ent).Coordinates) is not { } canvas)
            return;

        // Копия из архива при сохранении не дублируется: md5 уже есть.
        Comp<ImperialCanvasComponent>(canvas).NoSave = false;
        if (_container.TryGetContainer(ent, ImperialPaintingFrameComponent.ContainerId, out var container))
            _container.Insert(canvas, container);
        UpdateFrame(ent);
    }

    /// <summary>spawn_canvas() и fill_canvas(): холст подходящего размера с архивной картиной.</summary>
    public EntityUid? SpawnCanvas(ImperialArchivedPainting painting, Robust.Shared.Map.EntityCoordinates coords)
    {
        var proto = _proto.EnumeratePrototypes<EntityPrototype>()
            .FirstOrDefault(p => !p.Abstract
                                 && p.TryGetComponent<ImperialCanvasComponent>(out var c, _factory)
                                 && c.Width == painting.Width && c.Height == painting.Height);
        if (proto == null)
            return null;

        var uid = Spawn(proto.ID, coords);
        var canvas = Comp<ImperialCanvasComponent>(uid);
        var size = painting.Width * painting.Height;
        canvas.Pixels = new List<Color>(size);
        for (var i = 0; i < size; i++)
        {
            var hex = i * 6 + 6 <= painting.Data.Length ? painting.Data.Substring(i * 6, 6) : "ffffff";
            canvas.Pixels.Add(Color.TryFromHex("#" + hex) ?? Color.White);
        }

        canvas.Title = painting.Title;
        canvas.Author = painting.CreatorName;
        canvas.AuthorKey = painting.CreatorKey;
        canvas.Patron = painting.PatronName;
        canvas.PatronKey = painting.PatronKey;
        canvas.Medium = painting.Medium;
        canvas.Date = painting.CreationDate;
        canvas.FrameType = painting.FrameType;
        canvas.CreditValue = painting.CreditValue;
        canvas.Md5 = painting.Md5;
        canvas.Used = true;
        canvas.Finalized = true;
        canvas.LoadedFromArchive = true;
        canvas.NoSave = true;
        Dirty(uid, canvas);
        _meta.SetEntityName(uid, Loc.GetString("imperial-painting-name", ("title", canvas.Title)));
        return uid;
    }

    /// <summary>save_persistent(): в конце смены картины из архивных рамок сохраняются.</summary>
    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New != GameRunLevel.PostRound)
            return;

        var changed = false;
        var query = EntityQueryEnumerator<ImperialPaintingFrameComponent>();
        while (query.MoveNext(out var uid, out var frame))
        {
            if (frame.PersistenceId is not { } tag || CanvasOf(uid) is not { } canvas)
                continue;

            var comp = canvas.Comp;
            // Архивная картина: обновить меценатство и рамку.
            if (comp.LoadedFromArchive)
            {
                if (Archive.FirstOrDefault(p => p.Md5 == comp.Md5) is { } existing)
                {
                    existing.PatronKey = comp.PatronKey;
                    existing.PatronName = comp.Patron;
                    existing.CreditValue = comp.CreditValue;
                    existing.FrameType = comp.FrameType;
                    changed = true;
                }
                continue;
            }

            if (!comp.Finalized || comp.NoSave)
                continue;

            var md5 = Hash(comp);
            if (Archive.Any(p => p.Md5 == md5))
                continue;

            Archive.Add(new ImperialArchivedPainting
            {
                Md5 = md5,
                Title = comp.Title,
                CreatorKey = comp.AuthorKey,
                CreatorName = comp.Author,
                CreationDate = comp.Date,
                Tags = new List<string> { tag },
                PatronKey = comp.PatronKey,
                PatronName = comp.Patron,
                FrameType = comp.FrameType,
                CreditValue = comp.CreditValue,
                Width = comp.Width,
                Height = comp.Height,
                Medium = comp.Medium,
                Data = string.Concat(comp.Pixels.Select(p => p.ToHex().Substring(1, 6).ToLowerInvariant())),
            });
            changed = true;
        }

        if (changed)
            SaveArchive();
    }

    /// <summary>Админ-панель картин: удалить из архива.</summary>
    public bool DeleteArchived(string md5)
    {
        var removed = Archive.RemoveAll(p => p.Md5 == md5) > 0;
        if (removed)
            SaveArchive();
        return removed;
    }
}
