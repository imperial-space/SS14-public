using System.Linq;
using Content.Server.Antag;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.Mind;
using Content.Server.Objectives;
using Content.Server.Popups;
using Content.Shared.Actions;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.GameTicking.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Imperial.Spy;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Objectives.Components;
using Content.Shared.PDA;
using Content.Shared.Radio.Components;
using Content.Shared.Tag;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Imperial.Spy;

/// <summary>
/// /datum/antagonist/spy TG (code/modules/antagonists/spy/spy.dm): аплинк на КПК или ручке, случайные цели,
/// заказы общие для всех шпионов.
/// </summary>
public sealed class ImperialSpyRuleSystem : GameRuleSystem<ImperialSpyRuleComponent>
{
    private static readonly Color BriefingColor = Color.FromHex("#7a8ba3");
    private static readonly ProtoId<TagPrototype> PenTag = "Pen";
    private const string DefaultRule = "ImperialSpy";

    [Dependency] private readonly AntagSelectionSystem _antag = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly MindSystem _mind = default!;
    [Dependency] private readonly ObjectivesSystem _objectives = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly ItemSlotsSystem _itemSlots = default!;
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly MetaDataSystem _metaData = default!;
    [Dependency] private readonly ImperialSpyBountySystem _bounty = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ImperialSpyRuleComponent, AfterAntagEntitySelectedEvent>(OnAntagSelected);
        SubscribeLocalEvent<ImperialSpyBackupUplinkComponent, ImperialSpyCreateUplinkEvent>(OnCreateUplink);
        SubscribeLocalEvent<ImperialSpyCustomObjectiveComponent, ObjectiveAfterAssignEvent>(OnCustomAssigned);
        SubscribeLocalEvent<ImperialSpyCustomObjectiveComponent, ObjectiveGetProgressEvent>(OnCustomProgress);
    }

    private void OnAntagSelected(Entity<ImperialSpyRuleComponent> ent, ref AfterAntagEntitySelectedEvent args)
    {
        if (_mind.TryGetMind(args.EntityUid, out var mindId, out _))
            MakeSpy(ent, mindId, args.EntityUid);
    }

    /// <summary>Сделать игрока шпионом (админ-команда).</summary>
    public bool TryMakeSpy(ICommonSession player)
    {
        if (player.AttachedEntity is not { } body || !_mind.TryGetMind(body, out var mindId, out _)
            || HasComp<ImperialSpyComponent>(mindId))
            return false;

        var rule = _antag.ForceGetGameRuleEnt<ImperialSpyRuleComponent>(DefaultRule);
        _antag.MakeAntag(rule, player, rule.Comp.Definitions[0]);
        return HasComp<ImperialSpyComponent>(mindId);
    }

    /// <summary>on_gain(): аплинк, случайные цели и мелодия шпиона.</summary>
    private void MakeSpy(Entity<ImperialSpyRuleComponent> rule, EntityUid mindId, EntityUid body)
    {
        if (HasComp<ImperialSpyComponent>(mindId))
            return;

        var spy = EnsureComp<ImperialSpyComponent>(mindId);
        rule.Comp.Spies.Add(mindId);
        _bounty.EnsureHandler();

        if (!AutoCreateUplink(mindId, spy, body))
        {
            var backup = EnsureComp<ImperialSpyBackupUplinkComponent>(body);
            backup.Action = _actions.AddAction(body, rule.Comp.BackupAction);
        }

        GiveRandomObjectives(rule, mindId);

        var briefing = spy.Uplink != null
            ? Loc.GetString("imperial-spy-greeting", ("location", spy.UplinkLocation))
            : Loc.GetString("imperial-spy-greeting-no-uplink");
        _antag.SendBriefing(body, briefing, BriefingColor, rule.Comp.GreetSound);
    }

    /// <summary>auto_create_spy_uplink(): ручка или КПК, как в предпочтении «где аплинк» без импланта.</summary>
    private bool AutoCreateUplink(EntityUid mindId, ImperialSpyComponent spy, EntityUid body)
    {
        EntityUid? pda = null;
        if (_inventory.TryGetSlotEntity(body, "id", out var idSlot) && HasComp<PdaComponent>(idSlot))
            pda = idSlot;

        EntityUid? pen = pda != null ? _itemSlots.GetItemOrNull(pda.Value, PdaComponent.PdaPenSlotId) : null;
        pen ??= _inventory.GetHandOrInventoryEntities(body).Where(e => _tag.HasTag(e, PenTag)).Select(e => (EntityUid?) e).FirstOrDefault();

        var preferPen = _random.Prob(spy.AutoCreateUplinkChance);
        var item = preferPen ? pen ?? pda : pda ?? pen;
        if (item == null)
            return false;

        CreateUplink(mindId, spy, item.Value);
        return true;
    }

    /// <summary>create_spy_uplink(): uplink_location зависит от того, на чём аплинк.</summary>
    private void CreateUplink(EntityUid mindId, ImperialSpyComponent spy, EntityUid item)
    {
        _bounty.CreateUplink(item, mindId);
        spy.Uplink = item;

        if (HasComp<PdaComponent>(item))
            spy.UplinkLocation = Loc.GetString("imperial-spy-location-pda");
        else if (HasComp<HeadsetComponent>(item))
            spy.UplinkLocation = Loc.GetString("imperial-spy-location-headset");
        else if (Transform(item).ParentUid is var parent && HasComp<PdaComponent>(parent))
            spy.UplinkLocation = Loc.GetString("imperial-spy-location-pda-pen");
        else
            spy.UplinkLocation = Loc.GetString("imperial-spy-location-pen");
    }

    /// <summary>/datum/action/backup_uplink: КПК, ручка или гарнитура в активной руке становится аплинком.</summary>
    private void OnCreateUplink(Entity<ImperialSpyBackupUplinkComponent> ent, ref ImperialSpyCreateUplinkEvent args)
    {
        if (args.Handled)
            return;

        var user = ent.Owner;
        if (_hands.GetActiveItem(user) is not { } held)
        {
            _popup.PopupEntity(Loc.GetString("imperial-spy-backup-need-item"), user, user);
            return;
        }

        if (!HasComp<PdaComponent>(held) && !HasComp<HeadsetComponent>(held) && !_tag.HasTag(held, PenTag))
        {
            _popup.PopupEntity(Loc.GetString("imperial-spy-backup-invalid"), held, user);
            return;
        }

        if (!_mind.TryGetMind(user, out var mindId, out _) || !TryComp<ImperialSpyComponent>(mindId, out var spy))
            return;

        args.Handled = true;
        CreateUplink(mindId, spy, held);
        _popup.PopupEntity(Loc.GetString("imperial-spy-backup-created"), held, user);
        _actions.RemoveAction(user, ent.Comp.Action);
        RemComp<ImperialSpyBackupUplinkComponent>(user);
    }

    /// <summary>give_random_objectives(): 1–3 случайных, иногда защита, затем мученик, угон или побег.</summary>
    private void GiveRandomObjectives(Entity<ImperialSpyRuleComponent> rule, EntityUid mindId)
    {
        if (!TryComp<MindComponent>(mindId, out var mind))
            return;

        var count = _random.Next(1, 4);
        for (var i = 0; i < count; i++)
            AddObjective(mindId, mind, rule.Comp.CustomObjective);

        // protect / protect nonhuman / jailbreak / detain → в SS14 все четыре сводятся к защите цели.
        if (count < 3 && _random.Prob(rule.Comp.GiveRandomObjectivesChance))
            AddObjective(mindId, mind, rule.Comp.ProtectObjective);

        if (_random.Prob(rule.Comp.GiveRandomObjectivesChance2))
            AddObjective(mindId, mind, rule.Comp.MartyrObjective);
        else if (_random.Prob(rule.Comp.GiveRandomObjectivesChance3))
            AddObjective(mindId, mind, rule.Comp.HijackObjective);
        else
            AddObjective(mindId, mind, rule.Comp.EscapeObjective);
    }

    private void AddObjective(EntityUid mindId, MindComponent mind, EntProtoId proto)
    {
        if (_objectives.TryCreateObjective((mindId, mind), proto, out var objective))
            _mind.AddObjective(mindId, mind, objective.Value);
    }

    /// <summary>pick_list_replacements(SPY_OBJECTIVE_FILE, "objective_body").</summary>
    private void OnCustomAssigned(Entity<ImperialSpyCustomObjectiveComponent> ent, ref ObjectiveAfterAssignEvent args)
    {
        if (!_proto.TryIndex(ent.Comp.Flavor, out var flavor) || flavor.Bodies.Count == 0)
            return;

        var text = _random.Pick(flavor.Bodies);
        foreach (var (key, list) in flavor.Lists)
        {
            var token = $"@pick({key})";
            while (text.Contains(token) && list.Count > 0)
            {
                var index = text.IndexOf(token, StringComparison.Ordinal);
                text = text[..index] + _random.Pick(list) + text[(index + token.Length)..];
            }
        }

        _metaData.SetEntityName(ent, text, args.Meta);
    }

    /// <summary>objective/custom: выполненной её отмечает только администрация.</summary>
    private void OnCustomProgress(Entity<ImperialSpyCustomObjectiveComponent> ent, ref ObjectiveGetProgressEvent args)
    {
        args.Progress = 0f;
    }

    /// <summary>roundend_report(): сколько краж и какие награды.</summary>
    protected override void AppendRoundEndText(EntityUid uid,
        ImperialSpyRuleComponent component,
        GameRuleComponent gameRule,
        ref RoundEndTextAppendEvent args)
    {
        base.AppendRoundEndText(uid, component, gameRule, ref args);

        foreach (var mindId in component.Spies)
        {
            if (!TryComp<ImperialSpyComponent>(mindId, out var spy))
                continue;

            var name = CompOrNull<MindComponent>(mindId)?.CharacterName ?? Name(mindId);
            args.AddLine(Loc.GetString("imperial-spy-roundend", ("name", name), ("count", spy.BountiesClaimed)));
            if (spy.BountiesClaimed > 0)
                args.AddLine(Loc.GetString("imperial-spy-roundend-loot", ("loot", string.Join(", ", spy.Loot))));
        }
    }
}
