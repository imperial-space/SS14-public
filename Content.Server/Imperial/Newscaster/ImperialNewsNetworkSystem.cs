using System.Linq;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Shared.Imperial.Newscaster;

namespace Content.Server.Imperial.Newscaster;

/// <summary>
/// GLOB.news_network TG: каналы, статьи, комментарии, ордер на арест и заказы доски объявлений.
/// Сеть одна на смену и очищается при перезапуске.
/// </summary>
public sealed class ImperialNewsNetworkSystem : EntitySystem
{
    [Dependency] private readonly GameTicker _ticker = default!;

    /// <summary>NEWSCASTER_STATION_ANNOUNCEMENTS.</summary>
    public const string AnnouncementsChannel = "Объявления станции";

    /// <summary>NEWSCASTER_SPACE_BETTING.</summary>
    public const string BettingChannel = "Космические ставки";

    public readonly List<NewsChannel> Channels = new();
    public NewsWanted Wanted = new();
    public readonly List<NewsRequest> Requests = new();

    /// <summary>last_action: от него газета понимает, что вышло после печати.</summary>
    public int LastAction;

    private int _nextChannel = 1;
    private int _nextMessage;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
        Reset();
    }

    /// <summary>/datum/feed_network/New: два служебных закрытых канала.</summary>
    private void Reset()
    {
        Channels.Clear();
        Requests.Clear();
        Wanted = new NewsWanted();
        LastAction = 0;
        _nextChannel = 1;
        _nextMessage = 0;
        CreateChannel(AnnouncementsChannel, "SS13", Loc.GetString("imperial-news-announcements-desc"), true);
        CreateChannel(BettingChannel, "NtOS", Loc.GetString("imperial-news-betting-desc"), true);
    }

    public NewsChannel? Channel(int id) => Channels.FirstOrDefault(c => c.Id == id);

    public NewsChannel? Channel(string name) => Channels.FirstOrDefault(c => c.Name == name);

    public NewsChannel CreateChannel(string name, string author, string description, bool locked)
    {
        var channel = new NewsChannel
        {
            Id = _nextChannel++,
            Name = name,
            Author = author,
            Description = description,
            Locked = locked,
        };
        Channels.Add(channel);
        Changed(null);
        return channel;
    }

    /// <summary>submit_article: статья в канал; все терминалы сообщают о срочных новостях.</summary>
    public NewsMessage? SubmitArticle(string channelName, string author, string body, byte[]? photo = null, bool alert = true)
    {
        if (Channel(channelName) is not { } channel)
            return null;
        LastAction++;
        var message = new NewsMessage
        {
            Id = ++_nextMessage,
            Author = author,
            Body = body,
            Time = Timestamp(),
            Photo = photo,
            CreationTime = LastAction,
        };
        channel.Messages.Add(message);
        Changed(alert ? channel.Name : null);
        return message;
    }

    public void SubmitComment(NewsMessage message, string author, string body)
    {
        LastAction++;
        message.Comments.Add(new NewsComment { Author = author, Body = body, Time = Timestamp() });
        Changed(null);
    }

    public void SubmitWanted(string criminal, string crime, string author, byte[]? photo)
    {
        Wanted = new NewsWanted { Active = true, Criminal = criminal, Crime = crime, Author = author, Photo = photo };
        var ev = new ImperialNewsChangedEvent(null, true);
        RaiseLocalEvent(ref ev);
    }

    public void ClearWanted()
    {
        Wanted.Active = false;
        Changed(null);
    }

    public NewsMessage? Message(int id)
    {
        return Channels.SelectMany(c => c.Messages).FirstOrDefault(m => m.Id == id);
    }

    public void Changed(string? alertChannel)
    {
        var ev = new ImperialNewsChangedEvent(alertChannel, false);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>round_timestamp: время смены.</summary>
    public string Timestamp()
    {
        var time = _ticker.RoundDuration();
        return $"{(int) time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
    }

    public ImperialNewsChannelData ToData(NewsChannel channel, bool withMessages, int? upTo = null)
    {
        return new ImperialNewsChannelData
        {
            Id = channel.Id,
            Name = channel.Name,
            Author = channel.Author,
            Description = channel.Description,
            Locked = channel.Locked,
            Censored = channel.Censored,
            AuthorCensored = channel.AuthorCensored,
            Messages = withMessages
                ? channel.Messages.Where(m => upTo == null || m.CreationTime <= upTo).Select(ToData).ToList()
                : new List<ImperialNewsMessageData>(),
        };
    }

    public ImperialNewsMessageData ToData(NewsMessage message)
    {
        return new ImperialNewsMessageData
        {
            Id = message.Id,
            Author = message.Author,
            Body = message.Body,
            Time = message.Time,
            CensoredBody = message.CensoredBody,
            CensoredAuthor = message.CensoredAuthor,
            Photo = message.Photo,
            Comments = message.Comments.Select(c => new ImperialNewsCommentData { Author = c.Author, Body = c.Body, Time = c.Time }).ToList(),
        };
    }

    public ImperialNewsWantedData ToData(NewsWanted wanted)
    {
        return new ImperialNewsWantedData
        {
            Active = wanted.Active,
            Criminal = wanted.Criminal,
            Crime = wanted.Crime,
            Author = wanted.Author,
            Photo = wanted.Photo,
        };
    }
}

public sealed class NewsChannel
{
    public int Id;
    public string Name = string.Empty;
    public string Author = string.Empty;
    public string Description = string.Empty;
    public bool Locked;
    /// <summary>D-notice: канал признан опасным для станции.</summary>
    public bool Censored;
    public bool AuthorCensored;
    public readonly List<NewsMessage> Messages = new();
}

public sealed class NewsMessage
{
    public int Id;
    public string Author = string.Empty;
    public string Body = string.Empty;
    public string Time = string.Empty;
    public bool CensoredBody;
    public bool CensoredAuthor;
    public byte[]? Photo;
    public int CreationTime;
    public readonly List<NewsComment> Comments = new();
}

public sealed class NewsComment
{
    public string Author = string.Empty;
    public string Body = string.Empty;
    public string Time = string.Empty;
}

public sealed class NewsWanted
{
    public bool Active;
    public string Criminal = string.Empty;
    public string Crime = string.Empty;
    public string Author = string.Empty;
    public byte[]? Photo;
}

/// <summary>/datum/station_request: заказ на доске объявлений.</summary>
public sealed class NewsRequest
{
    public string Owner = string.Empty;
    public int Value;
    public string Description = string.Empty;
    public int AccountId;
    public readonly List<int> Applicants = new();
}

/// <summary>Сеть изменилась: терминалы обновляют окна; при новой статье или ордере — оповещают.</summary>
[ByRefEvent]
public record struct ImperialNewsChangedEvent(string? AlertChannel, bool WantedAlert);
