using System.Numerics;
using Content.Client.Imperial.UI;
using Content.Shared.Imperial.Spy;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Imperial.Spy;

/// <summary>SpyUplink.tsx TG: список заказов с цветом сложности и таймер до обновления.</summary>
public sealed class ImperialSpyUplinkBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private readonly IGameTiming _timing = default!;

    private DefaultWindow? _window;
    private BoxContainer? _root;
    private ImperialSpyTimerLabel? _timer;
    private TimeSpan _refreshAt;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = Loc.GetString("imperial-spy-ui-title");
        _window.SetSize = new Vector2(450, 615);
        _root = Tgui.VBox(4);
        _root.Margin = new Thickness(6);
        _window.Contents.AddChild(Tgui.Window(_root));
    }

    private static Color DifficultyColor(ImperialSpyDifficulty difficulty)
    {
        return difficulty switch
        {
            ImperialSpyDifficulty.Easy => Tgui.Good,
            ImperialSpyDifficulty.Medium => Tgui.Average,
            _ => Tgui.Bad,
        };
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not ImperialSpyUplinkState spy || _root == null)
            return;

        _refreshAt = spy.RefreshAt;
        _root.RemoveAllChildren();

        var list = Tgui.VBox(4);
        foreach (var bounty in spy.Bounties)
        {
            var body = Tgui.VBox(2);
            body.Margin = new Thickness(6, 0, 0, 0);
            body.AddChild(Tgui.Text(bounty.Name, DifficultyColor(bounty.Difficulty), bold: true));
            body.AddChild(Tgui.Paragraph($"[italic]{FormattedMessage.EscapeText(bounty.Help)}[/italic]", Tgui.Label));
            body.AddChild(Tgui.Text(Loc.GetString("imperial-spy-ui-reward", ("reward", bounty.Reward)), italic: true));

            // Dimmer: украдено или не по силам.
            if (bounty.Claimed)
                body.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-spy-ui-claimed"), Tgui.Bad));
            else if (!bounty.CanClaim)
                body.AddChild(Tgui.NoticeBox(Loc.GetString("imperial-spy-ui-cant-claim"), Tgui.Average));

            if (bounty.Claimed || !bounty.CanClaim)
                body.Modulate = new Color(1f, 1f, 1f, 0.6f);
            list.AddChild(Tgui.MakeSection(null, null, body));
        }

        _timer = new ImperialSpyTimerLabel(_timing, _refreshAt) { FontColorOverride = Tgui.Label };
        _root.AddChild(Tgui.MakeSection(Loc.GetString("imperial-spy-ui-title"), _timer, list));
    }
}

/// <summary>format_deciseconds(time_left): таймер обновления заказов, тикает каждый кадр.</summary>
public sealed class ImperialSpyTimerLabel(IGameTiming timing, TimeSpan refreshAt) : Label
{
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var left = refreshAt - timing.CurTime;
        if (left < TimeSpan.Zero)
            left = TimeSpan.Zero;
        Text = Loc.GetString("imperial-spy-ui-refresh", ("time", $"{(int) left.TotalMinutes % 60:00}:{left.Seconds:00}"));
    }
}
