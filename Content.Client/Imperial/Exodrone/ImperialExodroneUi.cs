using System.Linq;
using System.Numerics;
using Content.Client.Imperial.UI;
using Content.Shared.Imperial.Exodrone;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Imperial.Exodrone;

public static class ImperialExoUi
{
    public static string Time(TimeSpan time)
    {
        if (time < TimeSpan.Zero)
            time = TimeSpan.Zero;
        return $"{(int) time.TotalMinutes:00}:{time.Seconds:00}";
    }

    public static Control Image(IResourceCache cache, string? path)
    {
        if (string.IsNullOrEmpty(path))
            return new Control();
        if (!path.StartsWith('/'))
            path = $"/Textures/Imperial/Exodrone/Adventures/{path}.png";
        if (!cache.TryGetResource<TextureResource>(new ResPath(path), out var texture))
            return new Control();
        return new TextureRect
        {
            Texture = texture.Texture,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            MinSize = new Vector2(0, 160),
            MaxHeight = 220,
            HorizontalExpand = true,
        };
    }

    public static Control Site(ImperialExoSiteData site, IReadOnlyList<string> bands)
    {
        var box = Tgui.VBox(2);
        box.AddChild(Tgui.Text(site.Name, bold: true));
        box.AddChild(Tgui.LabeledList(
            ("Координаты", Tgui.Text(site.Coordinates)),
            ("Дальность", Tgui.Text(site.Distance.ToString()))));
        box.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(site.Description), Tgui.Label));
        if (site.PointScanComplete)
        {
            var list = Tgui.LabeledList();
            foreach (var band in bands)
                Tgui.AddItem(list, BandName(band), Tgui.Text(site.Bands.GetValueOrDefault(band).ToString()));
            box.AddChild(list);
        }
        return box;
    }

    public static string BandName(string band) => band switch
    {
        "Plasma absorption band" => "Полоса поглощения плазмы",
        "Hydrocarbons/Molecular oxygen" => "Углеводороды / молекулярный кислород",
        "Narrow-band radio waves" => "Узкополосные радиоволны",
        "Exotic Radiation" => "Экзотическое излучение",
        "Increased Density" => "Повышенная плотность",
        _ => band,
    };

    public static string ToolName(string tool) => tool switch
    {
        "welder" => "Сварка",
        "translator" => "Переводчик",
        "laser" => "Лазер",
        "multitool" => "Мультитул",
        "drill" => "Бур",
        _ => tool,
    };
}

/// <summary>ExodroneConsole.tsx TG.</summary>
public sealed class ImperialExodroneConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IResourceCache _cache = default!;

    private DefaultWindow? _window;
    private BoxContainer? _root;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = Loc.GetString("imperial-exodrone-console-title");
        _window.SetSize = new Vector2(620, 680);
        _root = Tgui.VBox(6);
        _root.Margin = new Thickness(6);
        _window.Contents.AddChild(Tgui.Window(_root));
    }

    private void Act(string action, string argument = "", NetEntity? target = null) =>
        SendMessage(new ImperialExodroneActionMessage(action, argument, target));

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not ImperialExodroneConsoleState s || _root == null)
            return;
        _root.RemoveAllChildren();

        if (s.SignalLost)
        {
            _root.AddChild(ImperialExoUi.Image(_cache, "signal_lost"));
            _root.AddChild(Tgui.NoticeBox("Связь с дроном потеряна.", Tgui.Bad));
            _root.AddChild(Tgui.Button("Подтвердить", () => Act("confirm_signal_lost"), Tgui.Average));
            return;
        }

        if (!s.HasDrone)
        {
            var list = Tgui.VBox(4);
            foreach (var drone in s.AllDrones)
            {
                var net = drone.Drone;
                var name = Tgui.VBox(0, Tgui.Text(drone.Name, bold: true), Tgui.Text(drone.Description, Tgui.Label));
                name.HorizontalExpand = true;
                list.AddChild(Tgui.HBox(4, name, Tgui.Button(drone.Controlled ? "Занят" : "Подключиться",
                    () => Act("select_drone", target: net), Tgui.Green, disabled: drone.Controlled)));
            }
            if (s.AllDrones.Count == 0)
                list.AddChild(Tgui.Text("Дронов не найдено.", Tgui.Label, italic: true));
            _root.AddChild(Tgui.MakeSection("Доступные дроны", null, list));
            return;
        }

        // Дрон
        var header = Tgui.VBox(4);
        header.AddChild(Tgui.ProgressBar(s.MaxIntegrity > 0 ? s.Integrity / s.MaxIntegrity : 0, Tgui.RangeColor(s.MaxIntegrity > 0 ? s.Integrity / s.MaxIntegrity : 0),
            $"Прочность: {s.Integrity:0} / {s.MaxIntegrity:0}"));
        _root.AddChild(Tgui.MakeSection(s.DroneName, Tgui.HBox(4,
            Tgui.Button("Отключиться", () => Act("end_control")),
            Tgui.Button("Самоуничтожение", () => Act("self_destruct"), Tgui.Bad, icon: "bomb")), header));

        _root.AddChild(BuildStatus(s));
        _root.AddChild(BuildCargo(s));

        var log = Tgui.VBox(1);
        foreach (var line in s.Log)
            log.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(line), Tgui.Label));
        _root.AddChild(Tgui.MakeSection("Журнал", null, log));
    }

    private Control BuildCargo(ImperialExodroneConsoleState s)
    {
        var box = Tgui.VBox(2);
        foreach (var entry in s.Cargo)
        {
            var label = Tgui.Text(entry.Type switch
            {
                "tool" => $"[Инструмент] {ImperialExoUi.ToolName(entry.Name)}",
                "cargo" => entry.Name,
                _ => "— свободно —",
            }, entry.Type == "empty" ? Tgui.Label : null);
            label.HorizontalExpand = true;
            var row = Tgui.HBox(4, label);
            var name = entry.Name;
            var target = entry.Entity;
            if (entry.Type == "tool" && s.Configurable)
                row.AddChild(Tgui.Button("Снять", () => Act("remove_tool", name), Tgui.Bad));
            else if (entry.Type == "cargo")
                row.AddChild(Tgui.Button("Сбросить", () => Act("jettison", target: target), Tgui.Average));
            box.AddChild(row);
        }

        if (s.Configurable)
        {
            var tools = new GridContainer { Columns = 3, HorizontalExpand = true };
            foreach (var tool in s.AllTools)
            {
                var id = tool.Id;
                var button = Tgui.Button(ImperialExoUi.ToolName(tool.Id), () => Act("add_tool", id), Tgui.Green, fluid: true);
                button.ToolTip = tool.Name;
                button.HorizontalExpand = true;
                tools.AddChild(button);
            }
            box.AddChild(Tgui.Text("Установить инструмент (занимает место в трюме):", Tgui.Label));
            box.AddChild(tools);
        }

        return Tgui.MakeSection("Трюм", null, box);
    }

    private Control SitesList(ImperialExodroneConsoleState s, int? current)
    {
        var list = Tgui.VBox(4);
        foreach (var site in s.Sites)
        {
            if (site.Id == current)
                continue;
            var id = site.Id.ToString();
            var info = Tgui.VBox(0,
                Tgui.Text(site.Name, bold: true),
                Tgui.Text($"{site.Coordinates} · дальность {site.Distance} · ~{ImperialExoUi.Time(TimeSpan.FromSeconds(s.TravelCoefficient * site.Distance))}", Tgui.Label));
            info.HorizontalExpand = true;
            list.AddChild(Tgui.HBox(4, info, Tgui.Button("Лететь", () => Act("start_travel", id), Tgui.Green, disabled: !s.CanTravel, icon: "rocket")));
        }
        if (s.Sites.Count == 0)
            list.AddChild(Tgui.Text("Нет известных мест. Найдите их консолью сканеров.", Tgui.Label, italic: true));
        if (!s.CanTravel && !string.IsNullOrEmpty(s.TravelError))
            list.AddChild(Tgui.NoticeBox(s.TravelError, Tgui.Average));
        return list;
    }

    private Control BuildStatus(ImperialExodroneConsoleState s)
    {
        var now = _timing.CurTime;
        switch (s.Status)
        {
            case ImperialExodroneStatus.Idle:
                return Tgui.MakeSection("На станции — выбор цели", null, SitesList(s, null));

            case ImperialExodroneStatus.Travel:
            {
                var left = s.TravelEnd - now;
                var ratio = s.TravelTime.TotalSeconds > 0 ? 1 - (float) (left.TotalSeconds / s.TravelTime.TotalSeconds) : 1;
                return Tgui.MakeSection("В полёте", null, Tgui.ProgressBar(Math.Clamp(ratio, 0, 1), Tgui.Blue, $"Осталось {ImperialExoUi.Time(left)}"));
            }

            case ImperialExodroneStatus.Busy:
                return Tgui.MakeSection("Занят", null, Tgui.VBox(4, Tgui.Text(s.WaitMessage),
                    Tgui.Text($"Осталось {ImperialExoUi.Time(s.WaitEnd - now)}", Tgui.Label)));

            case ImperialExodroneStatus.Adventure when s.Adventure is { } adventure:
            {
                var box = Tgui.VBox(6);
                box.AddChild(ImperialExoUi.Image(_cache, adventure.Image ?? "default"));
                box.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(adventure.Description)));
                foreach (var choice in adventure.Choices)
                {
                    var key = choice.Id;
                    box.AddChild(Tgui.Button(choice.Name, () => Act("adventure_choice", key), fluid: true));
                }
                return Tgui.MakeSection("Приключение", null, box);
            }

            case ImperialExodroneStatus.Exploration:
            {
                var box = Tgui.VBox(6);
                if (s.Event is { } e)
                {
                    box.AddChild(ImperialExoUi.Image(_cache, e.Image));
                    box.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(e.Description)));
                    var buttons = Tgui.HBox(4, Tgui.Button(e.ActionText, () => Act("start_event"), Tgui.Green, disabled: !e.ActionEnabled));
                    if (e.Skippable)
                        buttons.AddChild(Tgui.Button(e.IgnoreText, () => Act("skip_event")));
                    box.AddChild(buttons);
                    return Tgui.MakeSection("Событие", null, box);
                }

                // Описания мест и «больше ничего интересного» только пишутся в журнал — показываем последнюю запись тут,
                // иначе «Исследовать» выглядит как кнопка, которая ничего не делает.
                if (s.Log.Count > 0)
                    box.AddChild(Tgui.NoticeBox(s.Log[0], Tgui.Label));

                if (s.Site is { } site)
                {
                    box.AddChild(ImperialExoUi.Site(site, new List<string>()));
                    box.AddChild(Tgui.Button("Исследовать", () => Act("explore"), Tgui.Green, icon: "search"));
                    foreach (var ev in site.Events)
                    {
                        var id = ev.Id;
                        box.AddChild(Tgui.Button($"Вернуться: {ev.Name}", () => Act("explore_event", id), fluid: true));
                    }
                }
                box.AddChild(Tgui.Button("Вернуться на станцию", () => Act("start_travel"), Tgui.Average, disabled: !s.CanTravel, icon: "home"));
                box.AddChild(Tgui.Text("Лететь дальше:", Tgui.Label));
                box.AddChild(SitesList(s, s.Site?.Id));
                return Tgui.MakeSection("На месте", null, box);
            }
        }

        return new Control();
    }
}

/// <summary>ExoscannerConsole.tsx TG.</summary>
public sealed class ImperialExoscannerConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private readonly IGameTiming _timing = default!;

    private DefaultWindow? _window;
    private BoxContainer? _root;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = Loc.GetString("imperial-exoscanner-console-title");
        _window.SetSize = new Vector2(560, 600);
        _root = Tgui.VBox(6);
        _root.Margin = new Thickness(6);
        _window.Contents.AddChild(Tgui.Window(_root));
    }

    private void Act(string action, int site = -1) => SendMessage(new ImperialExoscannerActionMessage(action, site));

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not ImperialExoscannerConsoleState s || _root == null)
            return;
        _root.RemoveAllChildren();

        if (s.Failed)
        {
            _root.AddChild(Tgui.NoticeBox("Сканирование прервано: мощность антенн упала.", Tgui.Bad));
            _root.AddChild(Tgui.Button("Подтвердить", () => Act("confirm_fail"), Tgui.Average));
        }

        if (s.ScanInProgress)
        {
            _root.AddChild(Tgui.MakeSection("Идёт сканирование", Tgui.Button("Остановить", () => Act("stop_scan"), Tgui.Bad),
                Tgui.VBox(4, Tgui.Text(s.ScanDescription), Tgui.LabeledList(
                    ("Мощность", Tgui.Text($"{s.CurrentScanPower:0.##}")),
                    ("Осталось", Tgui.Text(ImperialExoUi.Time(s.ScanEnd - _timing.CurTime)))))));
        }

        if (s.SiteData is { } site)
        {
            var box = Tgui.VBox(6);
            box.AddChild(ImperialExoUi.Site(site, s.AllBands));
            if (s.ScanConditions.Count > 0)
            {
                var conditions = Tgui.VBox(2);
                foreach (var condition in s.ScanConditions)
                    conditions.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText("• " + condition), Tgui.Average));
                box.AddChild(Tgui.Text("Условия сканирования:", Tgui.Label));
                box.AddChild(conditions);
            }
            box.AddChild(Tgui.Text($"Мощность для этого места: {s.ScanPower:0.##}", Tgui.Label));
            box.AddChild(Tgui.HBox(4,
                Tgui.Button(site.PointScanComplete ? "Точечное: готово" : $"Точечное (~{ImperialExoUi.Time(s.PointScanEta)})",
                    () => Act("start_point_scan"), Tgui.Green, disabled: s.ScanInProgress || site.PointScanComplete || s.ScanPower <= 0),
                Tgui.Button(site.DeepScanComplete ? "Глубокое: готово" : $"Глубокое (~{ImperialExoUi.Time(s.DeepScanEta)})",
                    () => Act("start_deep_scan"), Tgui.Green, disabled: s.ScanInProgress || site.DeepScanComplete || s.ScanPower <= 0)));
            _root.AddChild(Tgui.MakeSection("Место", Tgui.Button("Назад", () => Act("select_site")), box));
            return;
        }

        var info = Tgui.LabeledList(
            ("Готовых антенн", Tgui.Text(s.Dishes.ToString())),
            ("Мощность", Tgui.Text($"{s.ScanPower:0.##}")));
        _root.AddChild(Tgui.MakeSection("Широкое сканирование", Tgui.Button(
            s.ScanPower > 0 ? $"Начать (~{ImperialExoUi.Time(s.WideScanEta)})" : "Нет антенн",
            () => Act("start_wide_scan"), Tgui.Green, disabled: s.ScanInProgress || s.ScanPower <= 0, icon: "satellite-dish"), info));

        var list = Tgui.VBox(4);
        foreach (var possible in s.PossibleSites)
        {
            var id = possible.Id;
            var name = Tgui.VBox(0, Tgui.Text(possible.Name, bold: true),
                Tgui.Text($"{possible.Coordinates} · дальность {possible.Distance}" +
                          (possible.DeepScanComplete ? " · глубокое" : possible.PointScanComplete ? " · точечное" : string.Empty), Tgui.Label));
            name.HorizontalExpand = true;
            list.AddChild(Tgui.HBox(4, name, Tgui.Button("Выбрать", () => Act("select_site", id))));
        }
        if (s.PossibleSites.Count == 0)
            list.AddChild(Tgui.Text("Мест пока нет. Запустите широкое сканирование.", Tgui.Label, italic: true));
        _root.AddChild(Tgui.MakeSection("Найденные места", null, list));
    }
}
