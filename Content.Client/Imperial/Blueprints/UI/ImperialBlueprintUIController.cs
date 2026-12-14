using Content.Client.Gameplay;
using Content.Client.Imperial.Blueprints.Types;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;

namespace Content.Client.Imperial.Blueprints.UI;

/// <summary>Связывает окно чертежей с <see cref="ImperialBlueprintSystem"/>.</summary>
public sealed class ImperialBlueprintUIController : UIController, IOnStateExited<GameplayState>
{
    [UISystemDependency] private readonly ImperialBlueprintSystem _blueprints = default!;

    private ImperialBlueprintWindow? _window;

    public void OnStateExited(GameplayState state)
    {
        _window?.Close();
        _window = null;
    }

    public void ToggleWindow()
    {
        if (_window is { IsOpen: true })
        {
            _window.Close();
            return;
        }

        _window ??= CreateWindow();
        _window.OpenCentered();
        Refresh();
    }

    private ImperialBlueprintWindow CreateWindow()
    {
        var window = new ImperialBlueprintWindow();
        window.OnSave += Save;
        window.OnRefresh += Refresh;
        window.OnOpenFolder += () => _blueprints.OpenFolder();
        return window;
    }

    private void Refresh()
    {
        if (_window == null)
            return;

        _window.SetGhostCount(_blueprints.GhostCount());

        var rows = new List<ImperialBlueprintRow>();
        foreach (var blueprint in _blueprints.List())
        {
            var row = new ImperialBlueprintRow(blueprint, _blueprints.SizeOf(blueprint));
            row.OnPlace += () => Place(blueprint);
            row.OnDelete += () => Delete(blueprint);
            rows.Add(row);
        }

        _window.SetRows(rows);
    }

    private void Save(string name)
    {
        _blueprints.TrySave(name, out var message);
        _window?.SetStatus(message);
        Refresh();
    }

    private void Place(ImperialBlueprint blueprint)
    {
        _blueprints.StartPlacing(blueprint);
        _window?.SetStatus(Loc.GetString("imperial-blueprint-placing", ("name", blueprint.Name)));
    }

    private void Delete(ImperialBlueprint blueprint)
    {
        _blueprints.Delete(blueprint);
        _window?.SetStatus(Loc.GetString("imperial-blueprint-deleted", ("name", blueprint.Name)));
        Refresh();
    }
}
