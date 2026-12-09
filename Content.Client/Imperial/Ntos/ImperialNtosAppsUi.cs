using System.Linq;
using System.Numerics;
using Content.Client.CartridgeLoader;
using Content.Client.Imperial.UI;
using Content.Shared.CartridgeLoader;
using Content.Shared.Imperial.Ntos;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client.Imperial.Ntos;

/// <summary>NtosStationAlertConsole.</summary>
public sealed partial class ImperialNtosAlarmsUi : ImperialNtosFragment
{
    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not ImperialNtosAlarmsUiState alarms)
            return;
        Root.RemoveAllChildren();
        foreach (var category in new[] { "Атмосфера", "Пожар" })
        {
            var list = Tgui.VBox(2);
            foreach (var alarm in alarms.Alarms.Where(a => a.Category == category))
                list.AddChild(Tgui.Text(alarm.Name, alarm.Danger ? Tgui.Bad : Tgui.Average));
            if (list.ChildCount == 0)
                list.AddChild(Tgui.Text("Тревог нет.", Tgui.Good));
            Root.AddChild(Tgui.MakeSection(category, null, list));
        }
        Root.AddChild(Tgui.Button("Обновить", () => Send(new ImperialNtosRefreshMessage()), icon: "sync"));
    }
}

/// <summary>NtosSupermatter.</summary>
public sealed partial class ImperialNtosSupermatterUi : ImperialNtosFragment
{
    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not ImperialNtosSupermatterUiState sm)
            return;
        Root.RemoveAllChildren();

        if (sm.Selected is { } selected && sm.Crystals.FirstOrDefault(c => c.Entity == selected) is { } crystal)
        {
            var info = Tgui.VBox(4);
            info.AddChild(Tgui.ProgressBar(crystal.Integrity / 100f, Tgui.RangeColor(crystal.Integrity / 100f), $"Целостность: {crystal.Integrity:0.#}%"));
            info.AddChild(Tgui.LabeledList(
                ("Место", Tgui.Text(crystal.Location)),
                ("Состояние", Tgui.Text(crystal.Active ? "Активирован" : "Неактивен", crystal.Active ? Tgui.Average : Tgui.Label)),
                ("Давление", Tgui.Text($"{crystal.Pressure:0.##} кПа")),
                ("Температура", Tgui.Text($"{crystal.Temperature:0.#} K"))));
            var gases = Tgui.LabeledList();
            foreach (var gas in crystal.Gases.OrderByDescending(g => g.Moles))
                Tgui.AddItem(gases, gas.Gas, Tgui.Text($"{gas.Percent:0.##}% ({gas.Moles:0.##} моль)"));
            info.AddChild(gases);
            Root.AddChild(Tgui.MakeSection(crystal.Name, Tgui.Button("Назад", () => Send(new ImperialNtosSupermatterSelectMessage(null))), info));
            return;
        }

        var list = Tgui.VBox(4);
        foreach (var c in sm.Crystals)
        {
            var net = c.Entity;
            var label = Tgui.VBox(0, Tgui.Text(c.Name, bold: true), Tgui.Text($"{c.Location} · {c.Integrity:0}%", Tgui.RangeColor(c.Integrity / 100f)));
            label.HorizontalExpand = true;
            list.AddChild(Tgui.HBox(4, label, Tgui.Button("Подробнее", () => Send(new ImperialNtosSupermatterSelectMessage(net)))));
        }
        if (sm.Crystals.Count == 0)
            list.AddChild(Tgui.Text("Кристаллы суперматерии не обнаружены.", Tgui.Label, italic: true));
        Root.AddChild(Tgui.MakeSection("Суперматерия", Tgui.Button("Обновить", () => Send(new ImperialNtosRefreshMessage()), icon: "sync"), list));
    }
}

/// <summary>Общий список единиц: боты, киборги, торгоматы.</summary>
public abstract partial class ImperialNtosUnitsUi : ImperialNtosFragment
{
    protected abstract string Title { get; }
    protected virtual bool Message => false;
    protected virtual string ChargeLabel => "Заряд";

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not ImperialNtosUnitsUiState units)
            return;
        Root.RemoveAllChildren();

        var list = Tgui.VBox(4);
        foreach (var unit in units.Units)
        {
            var box = Tgui.VBox(2);
            box.AddChild(Tgui.HBox(6, Tgui.Text(unit.Name, bold: true), Tgui.Text(unit.Status, unit.Ok ? Tgui.Good : Tgui.Bad)));
            box.AddChild(Tgui.Text(unit.Location, Tgui.Label));
            if (unit.Charge is { } charge)
                box.AddChild(Tgui.ProgressBar(charge / 100f, Tgui.RangeColor(charge / 100f), $"{ChargeLabel}: {charge:0}%"));
            if (Message)
            {
                var net = unit.Entity;
                var edit = new LineEdit { HorizontalExpand = true, PlaceHolder = "Сообщение…" };
                box.AddChild(Tgui.HBox(4, edit, Tgui.Button("Отправить", () =>
                {
                    Send(new ImperialNtosBorgMessage(net, edit.Text));
                    edit.Text = string.Empty;
                }, Tgui.Green)));
            }
            list.AddChild(Tgui.MakeSection(null, null, box));
        }
        if (units.Units.Count == 0)
            list.AddChild(Tgui.Text("Ничего не найдено.", Tgui.Label, italic: true));

        Root.AddChild(Tgui.MakeSection(Title, Tgui.Button("Обновить", () => Send(new ImperialNtosRefreshMessage()), icon: "sync"), list));
    }
}

/// <summary>NtosRoboControl.</summary>
public sealed partial class ImperialNtosBotsUi : ImperialNtosUnitsUi
{
    protected override string Title => "Боты станции";
}

/// <summary>NtosCyborgRemoteMonitor.</summary>
public sealed partial class ImperialNtosBorgsUi : ImperialNtosUnitsUi
{
    protected override string Title => "Киборги станции";
    protected override bool Message => true;
}

/// <summary>NtosRestock.</summary>
public sealed partial class ImperialNtosRestockUi : ImperialNtosUnitsUi
{
    protected override string Title => "Запасы торгоматов";
    protected override string ChargeLabel => "Заполнен";
}

/// <summary>NtosArcade.</summary>
public sealed partial class ImperialNtosArcadeUi : ImperialNtosFragment
{
    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not ImperialNtosArcadeUiState a)
            return;
        Root.RemoveAllChildren();

        var box = Tgui.VBox(6);
        box.AddChild(Tgui.Text(a.BossName, Tgui.Bad, 14, bold: true, align: Control.HAlignment.Center));
        box.AddChild(Tgui.ProgressBar(Math.Clamp(a.BossHp / 45f, 0, 1), Tgui.Bad, $"Здоровье врага: {a.BossHp}"));
        box.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(a.Status)));
        box.AddChild(Tgui.ProgressBar(Math.Clamp(a.PlayerHp / 30f, 0, 1), Tgui.Good, $"Ваше здоровье: {a.PlayerHp}"));
        box.AddChild(Tgui.ProgressBar(Math.Clamp(a.PlayerMp / 10f, 0, 1), Tgui.Blue, $"Ваша мана: {a.PlayerMp}"));

        if (a.Active)
        {
            box.AddChild(Tgui.HBox(4,
                Tgui.Button("Атака", () => Send(new ImperialNtosArcadeMessage("attack")), Tgui.Bad, icon: "fist-raised"),
                Tgui.Button("Лечение", () => Send(new ImperialNtosArcadeMessage("heal")), Tgui.Good, icon: "band-aid"),
                Tgui.Button("Мана", () => Send(new ImperialNtosArcadeMessage("recharge")), Tgui.Blue, icon: "magic")));
        }
        else
        {
            box.AddChild(Tgui.Button("Новая игра", () => Send(new ImperialNtosArcadeMessage("start")), Tgui.Green, icon: "gamepad"));
        }

        box.AddChild(Tgui.Text($"Билетов выиграно: {a.Tickets}", Tgui.Label));
        Root.AddChild(Tgui.MakeSection("Outbomb Cuban Pete", null, box));
    }
}

/// <summary>NtosNetChat.</summary>
public sealed partial class ImperialNtosChatUi : ImperialNtosFragment
{
    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not ImperialNtosChatUiState chat)
            return;
        Root.RemoveAllChildren();

        var nick = new LineEdit { Text = chat.Username, HorizontalExpand = true };
        Root.AddChild(Tgui.HBox(4, Tgui.Text("Ник:"), nick, Tgui.Button("Сменить", () => Send(new ImperialNtosChatMessage("nick", text: nick.Text)))));

        var channels = Tgui.VBox(2);
        foreach (var c in chat.Channels)
        {
            var id = c.Id;
            var label = Tgui.Text($"{c.Title} ({c.Members}){(c.Password ? " 🔒" : string.Empty)}", c.Id == chat.Active ? Tgui.Green : null);
            label.HorizontalExpand = true;
            var row = Tgui.HBox(4, label);
            if (c.Joined)
            {
                row.AddChild(Tgui.Button("Открыть", () => Send(new ImperialNtosChatMessage("join", id))));
                row.AddChild(Tgui.Button("Выйти", () => Send(new ImperialNtosChatMessage("leave", id)), Tgui.Bad));
            }
            else
            {
                var password = new LineEdit { PlaceHolder = "пароль", MinWidth = 70 };
                if (c.Password)
                    row.AddChild(password);
                row.AddChild(Tgui.Button("Войти", () => Send(new ImperialNtosChatMessage("join", id, password.Text)), Tgui.Green));
            }
            channels.AddChild(row);
        }
        var newChannel = new LineEdit { HorizontalExpand = true, PlaceHolder = "новый канал" };
        channels.AddChild(Tgui.HBox(4, newChannel, Tgui.Button("Создать", () => Send(new ImperialNtosChatMessage("create", text: newChannel.Text)), Tgui.Green)));
        Root.AddChild(Tgui.MakeSection("Каналы", null, channels));

        if (chat.Active is not { } active)
            return;

        var log = Tgui.VBox(1);
        foreach (var line in chat.Messages.TakeLast(40))
            log.AddChild(Tgui.Paragraph(FormattedMessage.EscapeText(line)));
        var input = new LineEdit { HorizontalExpand = true, PlaceHolder = "Сообщение…" };
        input.OnTextEntered += args =>
        {
            Send(new ImperialNtosChatMessage("send", active, args.Text));
            input.Text = string.Empty;
        };
        log.AddChild(Tgui.HBox(4, input, Tgui.Button("Отправить", () =>
        {
            Send(new ImperialNtosChatMessage("send", active, input.Text));
            input.Text = string.Empty;
        }, Tgui.Green)));
        log.AddChild(Tgui.Text("Участники: " + string.Join(", ", chat.Members), Tgui.Label));
        if (chat.IsOperator)
        {
            var pass = new LineEdit { HorizontalExpand = true, PlaceHolder = "пароль канала (пусто — без пароля)" };
            log.AddChild(Tgui.HBox(4, pass, Tgui.Button("Задать", () => Send(new ImperialNtosChatMessage("password", active, pass.Text)))));
        }
        Root.AddChild(Tgui.MakeSection(chat.Channels.FirstOrDefault(c => c.Id == active)?.Title ?? "Канал", null, log));
    }
}

/// <summary>
/// NtOS ноутбука и планшета (modular_computers): главное меню со списком программ, картридж в слоте можно установить.
/// </summary>
public sealed class ImperialNtosDeviceBoundUserInterface(EntityUid owner, Enum uiKey) : CartridgeLoaderBoundUserInterface(owner, uiKey)
{
    private DefaultWindow? _window;
    private BoxContainer? _programs;
    private BoxContainer? _content;
    private Label? _title;
    private Control? _fragment;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.SetSize = new Vector2(760, 560);

        _programs = Tgui.VBox(2);
        _programs.MinWidth = 190;
        _content = Tgui.VBox(4);
        _content.HorizontalExpand = true;
        _content.VerticalExpand = true;
        _title = Tgui.Text("NtOS", bold: true);

        var left = Tgui.VBox(4, Tgui.Button("Главная", () => DeactivateActiveCartridge(), icon: "home"), Tgui.Window(_programs));
        left.MinWidth = 200;
        var right = Tgui.VBox(4, _title, _content);
        right.HorizontalExpand = true;
        _window.Contents.AddChild(Tgui.HBox(6, left, right));
        ShowHome();
    }

    private void ShowHome()
    {
        if (_content == null || _fragment != null)
            return;
        _content.RemoveAllChildren();
        _content.AddChild(Tgui.Paragraph("Добро пожаловать в NtOS. Выберите программу слева. Новые программы скачиваются загрузчиком NTNet, картридж в слоте можно установить."));
        if (_title != null)
            _title.Text = "NtOS";
    }

    protected override void AttachCartridgeUI(Control cartridgeUIFragment, string? title)
    {
        if (_content == null)
            return;
        _content.RemoveAllChildren();
        _fragment = cartridgeUIFragment;
        cartridgeUIFragment.HorizontalExpand = true;
        cartridgeUIFragment.VerticalExpand = true;
        _content.AddChild(cartridgeUIFragment);
        if (_title != null)
            _title.Text = title ?? "NtOS";
    }

    protected override void DetachCartridgeUI(Control cartridgeUIFragment)
    {
        _content?.RemoveChild(cartridgeUIFragment);
        _fragment = null;
        ShowHome();
    }

    protected override void UpdateAvailablePrograms(List<(EntityUid, CartridgeComponent)> programs)
    {
        if (_programs == null)
            return;
        _programs.RemoveAllChildren();
        foreach (var (uid, cartridge) in programs.OrderBy(p => Loc.GetString(p.Item2.ProgramName)))
        {
            var program = uid;
            var name = Loc.GetString(cartridge.ProgramName);
            if (cartridge.InstallationStatus == InstallationStatus.Cartridge)
            {
                _programs.AddChild(Tgui.HBox(2,
                    Tgui.Button(name, () => ActivateCartridge(program), fluid: true),
                    Tgui.Button("Установить", () => InstallCartridge(program), Tgui.Green)));
                continue;
            }

            var row = Tgui.HBox(2, Tgui.Button(name, () => ActivateCartridge(program), fluid: true));
            if (cartridge.InstallationStatus == InstallationStatus.Installed)
                row.AddChild(Tgui.Button("✕", () => UninstallCartridge(program), Tgui.Bad));
            _programs.AddChild(row);
        }
    }
}
