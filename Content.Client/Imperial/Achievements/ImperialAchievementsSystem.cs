using System.Linq;
using System.Numerics;
using Content.Client.Message;
using Content.Shared.Imperial.Achievements;
using Content.Shared.Imperial.ICCVar;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client.Imperial.Achievements;

/// <summary>Окно Check Achievements TG и звук при получении.</summary>
public sealed class ImperialAchievementsSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    private ImperialAchievementsWindow? _window;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<ImperialAchievementsStateEvent>(OnState);
        SubscribeNetworkEvent<ImperialAchievementUnlockedEvent>(OnUnlocked);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
    }

    public void OpenWindow()
    {
        RaiseNetworkEvent(new ImperialAchievementsRequestEvent());
    }

    private void OnState(ImperialAchievementsStateEvent ev)
    {
        if (_window == null || _window.Disposed)
        {
            _window = new ImperialAchievementsWindow(_cfg, _proto, _sprite);
            _window.OnClose += () => _window = null;
        }

        _window.Populate(ev);
        if (!_window.IsOpen)
            _window.OpenCentered();
    }

    private void OnUnlocked(ImperialAchievementUnlockedEvent ev)
    {
        var choice = _cfg.GetCVar(ICCVars.AchievementSound);
        foreach (var (id, path, volume) in ImperialAchievements.Sounds)
        {
            if (id != choice || path == string.Empty)
                continue;
            _audio.PlayGlobal(new SoundPathSpecifier(path), Filter.Local(), false, AudioParams.Default.WithVolume(volume));
        }
    }
}

public sealed class ImperialAchievementsWindow : DefaultWindow
{
    private readonly IConfigurationManager _cfg;
    private readonly IPrototypeManager _proto;
    private readonly SpriteSystem _sprite;
    private readonly TabContainer _tabs;
    private readonly Label _summary;

    public ImperialAchievementsWindow(IConfigurationManager cfg, IPrototypeManager proto, SpriteSystem sprite)
    {
        _cfg = cfg;
        _proto = proto;
        _sprite = sprite;
        Title = Loc.GetString("imperial-achievements-window-title");
        MinSize = new Vector2(620, 560);

        _tabs = new TabContainer { VerticalExpand = true };
        _summary = new Label { HorizontalExpand = true };

        var sound = new OptionButton();
        var current = _cfg.GetCVar(ICCVars.AchievementSound);
        for (var i = 0; i < ImperialAchievements.Sounds.Length; i++)
        {
            var id = ImperialAchievements.Sounds[i].Id;
            sound.AddItem(Loc.GetString($"imperial-achievements-sound-{id}"), i);
            if (id == current)
                sound.SelectId(i);
        }
        sound.OnItemSelected += args =>
        {
            sound.SelectId(args.Id);
            _cfg.SetCVar(ICCVars.AchievementSound, ImperialAchievements.Sounds[args.Id].Id);
            _cfg.SaveToFile();
        };

        var bottom = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        bottom.AddChild(_summary);
        bottom.AddChild(new Label { Text = Loc.GetString("imperial-achievements-sound"), Margin = new Thickness(0, 0, 4, 0) });
        bottom.AddChild(sound);

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        root.AddChild(_tabs);
        root.AddChild(bottom);
        Contents.AddChild(root);
    }

    public void Populate(ImperialAchievementsStateEvent state)
    {
        var current = _tabs.CurrentTab;
        _tabs.RemoveAllChildren();

        var entries = state.Entries.ToDictionary(e => e.Id);
        var mostTimes = state.MostUnlocked != null && entries.TryGetValue(state.MostUnlocked, out var most) ? most.TimesAchieved : 0;
        var mostName = state.MostUnlocked != null && _proto.TryIndex<ImperialAchievementPrototype>(state.MostUnlocked, out var mostProto)
            ? Loc.GetString(mostProto.Name)
            : string.Empty;

        var unlocked = 0;
        var total = 0;
        foreach (var category in ImperialAchievements.Categories)
        {
            var protos = _proto.EnumeratePrototypes<ImperialAchievementPrototype>()
                .Where(p => p.Category == category)
                .OrderBy(p => p.ID)
                .ToList();
            if (protos.Count == 0)
                continue;

            var list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(4) };
            foreach (var proto in protos)
            {
                var entry = entries.GetValueOrDefault(proto.ID) ?? new ImperialAchievementEntry { Id = proto.ID };
                if (!proto.Score)
                {
                    total++;
                    if (entry.Value > 0)
                        unlocked++;
                }
                list.AddChild(BuildRow(proto, entry, state.MostUnlocked, mostTimes, mostName));
            }

            var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
            scroll.AddChild(list);
            _tabs.AddChild(scroll);
            TabContainer.SetTabTitle(scroll, Loc.GetString($"imperial-achievements-category-{category}"));
        }

        if (current < _tabs.ChildCount)
            _tabs.CurrentTab = current;
        _summary.Text = Loc.GetString("imperial-achievements-summary", ("count", unlocked), ("total", total));
    }

    private Control BuildRow(ImperialAchievementPrototype proto, ImperialAchievementEntry entry, string? mostId, int mostTimes, string mostName)
    {
        var achieved = entry.Value > 0;
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        row.AddChild(new TextureRect
        {
            Texture = _sprite.Frame0(proto.Icon),
            TextureScale = new Vector2(1f, 1f),
            Stretch = TextureRect.StretchMode.KeepCentered,
            MinSize = new Vector2(80, 80),
            Modulate = achieved || proto.Score ? Color.White : Color.FromHex("#555555"),
            VerticalAlignment = VAlignment.Top,
        });

        var text = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true, Margin = new Thickness(6, 0, 0, 0) };
        var title = new RichTextLabel();
        title.SetMarkup($"[bold]{FormattedEscape(Loc.GetString(proto.Name))}[/bold]");
        text.AddChild(title);
        var desc = new RichTextLabel();
        desc.SetMarkup($"[color=#b0b0b0]{FormattedEscape(Loc.GetString(proto.Description))}[/color]");
        text.AddChild(desc);

        if (proto.Score)
        {
            text.AddChild(new Label { Text = Loc.GetString("imperial-achievements-score", ("value", entry.Value)) });
            if (proto.HighScores && entry.HighScores.Count > 0)
            {
                text.AddChild(new Label { Text = Loc.GetString("imperial-achievements-high"), FontColorOverride = Color.FromHex("#ffcc66") });
                for (var i = 0; i < entry.HighScores.Count; i++)
                {
                    var high = entry.HighScores[i];
                    text.AddChild(new Label { Text = Loc.GetString("imperial-achievements-high-line", ("place", i + 1), ("name", high.Name), ("value", high.Value)) });
                }
            }

            if (proto.Progress && entry.ProgressEntries.Count > 0)
            {
                var names = entry.ProgressEntries
                    .Select(id => _proto.TryIndex<EntityPrototype>(id, out var ent) ? ent.Name : id)
                    .OrderBy(n => n);
                var progress = new RichTextLabel();
                progress.SetMarkup($"{FormattedEscape(Loc.GetString("imperial-achievements-progress"))} [color=#b0b0b0]{FormattedEscape(string.Join(", ", names))}[/color]");
                text.AddChild(progress);
            }
        }
        else
        {
            var status = new Label
            {
                Text = $"{Loc.GetString(achieved ? "imperial-achievements-unlocked" : "imperial-achievements-locked")} · {Loc.GetString("imperial-achievements-times", ("count", entry.TimesAchieved))}",
                FontColorOverride = achieved ? Color.FromHex("#4cd964") : Color.FromHex("#888888"),
                MouseFilter = MouseFilterMode.Stop,
            };

            // get_ui_data(): подсказка с долей от самого частого достижения.
            if (mostId == null || mostTimes == 0)
                status.ToolTip = Loc.GetString("imperial-achievements-tooltip-none");
            else if (mostId == proto.ID)
                status.ToolTip = Loc.GetString("imperial-achievements-tooltip-most");
            else
            {
                var percent = Math.Floor(entry.TimesAchieved * 10000f / mostTimes) / 100f;
                status.ToolTip = Loc.GetString("imperial-achievements-tooltip-percent", ("percent", percent), ("name", mostName));
            }
            text.AddChild(status);
        }

        row.AddChild(text);
        return row;
    }

    private static string FormattedEscape(string text) => Robust.Shared.Utility.FormattedMessage.EscapeText(text);
}

/// <summary>achievements — открыть окно достижений.</summary>
public sealed class ImperialAchievementsCommand : LocalizedEntityCommands
{
    [Dependency] private readonly ImperialAchievementsSystem _achievements = default!;

    public override string Command => "achievements";
    public override string Description => Loc.GetString("cmd-achievements-desc");
    public override string Help => Loc.GetString("cmd-achievements-help");

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        _achievements.OpenWindow();
    }
}
