using System.Linq;
using Content.Server.Antag;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.Imperial.Mood;
using Content.Server.Mind;
using Content.Server.Objectives;
using Content.Server.Objectives.Systems;
using Content.Server.Popups;
using Content.Shared.Examine;
using Content.Shared.GameTicking.Components;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Imperial.Mood;
using Content.Shared.Imperial.Vending;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Objectives.Components;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Speech;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.StatusEffectNew;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.Obsessed;

/// <summary>
/// Одержимый TG 1 в 1 (code/modules/antagonists/obsessed/obsessed.dm, code/datums/brain_damage/creepy_trauma.dm):
/// травма выбирает одержимость среди экипажа, тикает раз в 2 секунды, пока цель в поле зрения, и выдаёт цели.
/// </summary>
public sealed class ImperialObsessedRuleSystem : GameRuleSystem<ImperialObsessedRuleComponent>
{
    [Dependency] private readonly Content.Server.Imperial.Helpers.Schedule.ImperialScheduleSystem _schedule = default!;
    private static readonly Color BriefingColor = Color.FromHex("#c02f6c");
    private const string DefaultRule = "ImperialObsessed";
    private const float ViewRange = 7f;
    private static readonly TimeSpan TickTime = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SevereAway = TimeSpan.FromMinutes(3);

    /// <summary>trait_obsessions: капеллан достаётся одухотворённым в первую очередь.</summary>
    private static readonly Dictionary<string, string> TraitObsessions = new()
    {
        ["Chaplain"] = "spiritual",
    };

    [Dependency] private readonly AntagSelectionSystem _antag = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly MindSystem _mind = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly ObjectivesSystem _objectives = default!;
    [Dependency] private readonly TargetObjectiveSystem _targetObjective = default!;
    [Dependency] private readonly SharedJobSystem _job = default!;
    [Dependency] private readonly SharedRoleSystem _roles = default!;
    [Dependency] private readonly ExamineSystemShared _examine = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly MetaDataSystem _metaData = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly ImperialMoodSystem _mood = default!;
    [Dependency] private readonly SharedStutteringSystem _stutter = default!;
    [Dependency] private readonly StatusEffectsSystem _status = default!;

    private static readonly EntProtoId MindRoleImperialObsessed = "MindRoleImperialObsessed";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ImperialObsessedRuleComponent, AfterAntagEntitySelectedEvent>(OnAntagSelected);
        SubscribeLocalEvent<ImperialObsessionComponent, InteractionSuccessEvent>(OnHugged);
        SubscribeLocalEvent<ImperialObsessionComponent, ExaminedEvent>(OnStare);
        SubscribeLocalEvent<ImperialObsessedSpeakerComponent, AccentGetEvent>(OnSpeech);

        SubscribeLocalEvent<ImperialObsessedObjectiveComponent, ObjectiveAssignedEvent>(OnObjectiveAssigned);
        SubscribeLocalEvent<ImperialObsessedObjectiveComponent, ObjectiveAfterAssignEvent>(OnObjectiveAfterAssign,
            after: new[] { typeof(TargetObjectiveSystem) });
        SubscribeLocalEvent<ImperialObsessedObjectiveComponent, ObjectiveGetProgressEvent>(OnObjectiveProgress);
    }

    #region Создание

    private void OnAntagSelected(Entity<ImperialObsessedRuleComponent> ent, ref AfterAntagEntitySelectedEvent args)
    {
        if (!_mind.TryGetMind(args.EntityUid, out var mindId, out _))
            return;

        // Травма без одержимости снимается сама (lose_text = ""), роль остаётся без целей.
        if (!MakeObsessed(ent, mindId, args.EntityUid, null))
            Log.Warning($"Obsessed {ToPrettyString(args.EntityUid)} found no obsession");
    }

    /// <summary>admin_add(): сделать игрока одержимым, цель можно указать или выбрать случайно.</summary>
    public bool TryMakeObsessed(ICommonSession player, EntityUid? target)
    {
        if (player.AttachedEntity is not { } body || !_mind.TryGetMind(body, out var mindId, out _)
            || HasComp<ImperialObsessedComponent>(mindId))
            return false;

        if (target != null && (target == body || !_mind.TryGetMind(target.Value, out _, out _)))
            return false;

        var rule = _antag.ForceGetGameRuleEnt<ImperialObsessedRuleComponent>(DefaultRule);
        var obsession = target ?? FindObsession(body, mindId);
        if (obsession == null)
            return false;

        if (!_roles.MindHasRole<ImperialObsessedRoleComponent>(mindId))
            _roles.MindAddRole(mindId, MindRoleImperialObsessed, silent: true);

        return MakeObsessed((rule.Owner, Comp<ImperialObsessedRuleComponent>(rule)), mindId, body, obsession);
    }

    /// <summary>on_gain(): найти одержимость, выдать цели и поприветствовать.</summary>
    private bool MakeObsessed(Entity<ImperialObsessedRuleComponent> rule, EntityUid mindId, EntityUid body, EntityUid? obsession)
    {
        obsession ??= FindObsession(body, mindId);
        if (obsession is not { } target || !_mind.TryGetMind(target, out var targetMind, out _))
            return false;

        var comp = EnsureComp<ImperialObsessedComponent>(mindId);
        comp.Obsession = target;
        comp.ObsessionMind = targetMind;
        comp.ObsessionName = Name(target);
        comp.NextTick = _timing.CurTime + TickTime;
        comp.Heirloom = CompOrNull<ImperialQuirkFamilyHeirloomComponent>(target)?.Item is { } heirloom && !Deleted(heirloom) ? heirloom : null;
        EnsureComp<ImperialObsessionComponent>(target).ObsessedMinds.Add(mindId);
        EnsureComp<ImperialObsessedSpeakerComponent>(body).Mind = mindId;

        if (!rule.Comp.Obsessed.Contains(mindId))
            rule.Comp.Obsessed.Add(mindId);

        ForgeObjectives(rule, mindId, comp);
        Greet(rule, mindId);
        Log.Info($"{ToPrettyString(body)} has developed an obsession with {ToPrettyString(target)}.");
        return true;
    }

    /// <summary>find_obsession(): живой член экипажа с игроком, сначала особые по чертам.</summary>
    private EntityUid? FindObsession(EntityUid owner, EntityUid ownerMind)
    {
        var special = new List<EntityUid>();
        var possible = new List<EntityUid>();
        TryComp<ImperialMoodComponent>(owner, out var mood);

        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } player || player == owner || !_mobState.IsAlive(player)
                || !HasComp<HumanoidProfileComponent>(player) || !_mind.TryGetMind(player, out var mindId, out _)
                || mindId == ownerMind)
                continue;

            // JOB_CREW_MEMBER: только экипаж с должностью.
            if (!_job.MindTryGetJobId(mindId, out var job) || job == null)
                continue;

            if (TraitObsessions.TryGetValue(job.Value.Id, out var trait) && mood != null && _mood.HasPersonality(mood, trait))
                special.Add(player);
            possible.Add(player);
        }

        if (special.Count > 0)
            return _random.Pick(special);
        return possible.Count > 0 ? _random.Pick(possible) : null;
    }

    private void Greet(Entity<ImperialObsessedRuleComponent> rule, EntityUid mindId)
    {
        if (!TryComp<MindComponent>(mindId, out var mind) || mind.OwnedEntity is not { } body)
            return;

        _antag.SendBriefing(body, Loc.GetString("imperial-obsessed-greeting"), BriefingColor, rule.Comp.GreetSound);
    }

    #endregion

    #region Цели

    /// <summary>forge_objectives(): три случайные цели из spendtime/polaroid/hug/heirloom/jealous и «убить» последней.</summary>
    private void ForgeObjectives(Entity<ImperialObsessedRuleComponent> rule, EntityUid mindId, ImperialObsessedComponent comp)
    {
        if (!TryComp<MindComponent>(mindId, out var mind))
            return;

        var left = new List<EntProtoId> { rule.Comp.SpendTimeObjective, rule.Comp.PolaroidObjective, rule.Comp.HugObjective };
        if (comp.Heirloom != null)
            left.Add(rule.Comp.HeirloomObjective);

        // Если коллег нет, ревность выберет кого-то со станции. Капитану не достаётся.
        if (!_job.MindTryGetJobId(comp.ObsessionMind, out var job) || job?.Id != "Captain")
            left.Add(rule.Comp.JealousObjective);

        for (var i = 0; i < rule.Comp.ObjectivesToGenerate && left.Count > 0; i++)
        {
            var chosen = _random.PickAndTake(left);
            if (_objectives.TryCreateObjective((mindId, mind), chosen, out var objective))
                _mind.AddObjective(mindId, mind, objective.Value);
        }

        if (_objectives.TryCreateObjective((mindId, mind), rule.Comp.KillObjective, out var kill))
            _mind.AddObjective(mindId, mind, kill.Value);
    }

    private void OnObjectiveAssigned(Entity<ImperialObsessedObjectiveComponent> ent, ref ObjectiveAssignedEvent args)
    {
        if (!TryComp<ImperialObsessedComponent>(args.MindId, out var obsessed))
        {
            args.Cancelled = true;
            return;
        }

        ent.Comp.ObsessionMind = obsessed.ObsessionMind;
        ent.Comp.ObsessionName = obsessed.ObsessionName;

        switch (ent.Comp.Kind)
        {
            case ImperialObsessedObjectiveKind.Kill:
                _targetObjective.SetTarget(ent, obsessed.ObsessionMind);
                break;
            case ImperialObsessedObjectiveKind.SpendTime:
                // timer = 1800 + pick(-600, 0)
                ent.Comp.TimeTotal = TimeSpan.FromMinutes(_random.Prob(ent.Comp.ObjectiveAssignedSpendTimeChance) ? 4 : 5);
                ent.Comp.TimeLeft = ent.Comp.TimeTotal;
                obsessed.SpendTimeObjective = ent;
                break;
            case ImperialObsessedObjectiveKind.Hug:
                ent.Comp.HugsNeeded = _random.Next(4, 7);
                break;
            case ImperialObsessedObjectiveKind.Heirloom:
                if (obsessed.Heirloom == null)
                {
                    args.Cancelled = true;
                    return;
                }
                ent.Comp.Heirloom = obsessed.Heirloom;
                break;
            case ImperialObsessedObjectiveKind.Jealous:
                if (FindCoworker(obsessed.ObsessionMind, args.MindId) is not { } coworker)
                {
                    args.Cancelled = true;
                    return;
                }
                _targetObjective.SetTarget(ent, coworker);
                break;
        }
    }

    /// <summary>find_coworker(): живой член экипажа из отдела одержимости, иначе любой с должностью.</summary>
    private EntityUid? FindCoworker(EntityUid obsessionMind, EntityUid ownerMind)
    {
        if (!_job.MindTryGetJobId(obsessionMind, out var oldJob) || oldJob == null)
            return null;

        _job.TryGetAllDepartments(oldJob.Value, out var ourDepartments);
        var viable = new List<EntityUid>();
        var all = new List<EntityUid>();

        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var mindId, out var mind))
        {
            if (mindId == obsessionMind || mindId == ownerMind || mind.OwnedEntity is not { } body || !_mobState.IsAlive(body)
                || !HasComp<HumanoidProfileComponent>(body) || HasComp<ImperialObsessedComponent>(mindId))
                continue;
            if (!_job.MindTryGetJobId(mindId, out var job) || job == null)
                continue;

            all.Add(mindId);
            _job.TryGetAllDepartments(job.Value, out var departments);
            if (departments.Any(d => ourDepartments.Any(o => o.ID == d.ID)))
                viable.Add(mindId);
        }

        if (viable.Count > 0)
            return _random.Pick(viable);
        return all.Count > 0 ? _random.Pick(all) : null;
    }

    /// <summary>update_explanation_text() каждой цели.</summary>
    private void OnObjectiveAfterAssign(Entity<ImperialObsessedObjectiveComponent> ent, ref ObjectiveAfterAssignEvent args)
    {
        var name = ent.Comp.ObsessionName;
        string? title = ent.Comp.Kind switch
        {
            ImperialObsessedObjectiveKind.Kill => Loc.GetString("imperial-obsessed-objective-kill",
                ("name", name), ("job", _job.MindTryGetJobName(ent.Comp.ObsessionMind))),
            ImperialObsessedObjectiveKind.SpendTime => Loc.GetString("imperial-obsessed-objective-spendtime",
                ("name", name), ("minutes", (int) ent.Comp.TimeTotal.TotalMinutes)),
            ImperialObsessedObjectiveKind.Polaroid => Loc.GetString("imperial-obsessed-objective-polaroid", ("name", name)),
            ImperialObsessedObjectiveKind.Hug => Loc.GetString("imperial-obsessed-objective-hug",
                ("name", name), ("count", ent.Comp.HugsNeeded)),
            ImperialObsessedObjectiveKind.Heirloom => Loc.GetString("imperial-obsessed-objective-heirloom",
                ("name", name), ("item", ent.Comp.Heirloom is { } heirloom ? Name(heirloom) : "?")),
            ImperialObsessedObjectiveKind.Jealous => _targetObjective.GetTarget(ent, out var target)
                ? Loc.GetString("imperial-obsessed-objective-jealous", ("name", MindName(target.Value)), ("old", name))
                : null,
            _ => null,
        };

        if (title != null)
            _metaData.SetEntityName(ent, title, args.Meta);
    }

    private string MindName(EntityUid mindId)
    {
        return CompOrNull<MindComponent>(mindId)?.CharacterName ?? Name(mindId);
    }

    /// <summary>check_completion() целей, которые не считает KillPersonCondition.</summary>
    private void OnObjectiveProgress(Entity<ImperialObsessedObjectiveComponent> ent, ref ObjectiveGetProgressEvent args)
    {
        switch (ent.Comp.Kind)
        {
            case ImperialObsessedObjectiveKind.SpendTime:
                args.Progress = ent.Comp.TimeTotal <= TimeSpan.Zero
                    ? 1f
                    : Math.Clamp(1f - (float) (ent.Comp.TimeLeft / ent.Comp.TimeTotal), 0f, 1f);
                break;
            case ImperialObsessedObjectiveKind.Hug:
                var hugs = CompOrNull<ImperialObsessedComponent>(args.MindId)?.HugCount ?? 0;
                args.Progress = ent.Comp.HugsNeeded <= 0 ? 1f : Math.Clamp(hugs / (float) ent.Comp.HugsNeeded, 0f, 1f);
                break;
            case ImperialObsessedObjectiveKind.Polaroid:
                args.Progress = HasPolaroid(args.Mind, ent.Comp.ObsessionMind) ? 1f : 0f;
                break;
            case ImperialObsessedObjectiveKind.Heirloom:
                args.Progress = ent.Comp.Heirloom is { } heirloom && args.Mind.OwnedEntity is { } body
                    && !Deleted(heirloom) && IsCarrying(body, heirloom) ? 1f : 0f;
                break;
        }
    }

    /// <summary>polaroid/check_completion(): снимок, где цель жива, лежит где-то при одержимом.</summary>
    private bool HasPolaroid(MindComponent mind, EntityUid? obsessionMind)
    {
        if (mind.OwnedEntity is not { } body || obsessionMind == null
            || CompOrNull<MindComponent>(obsessionMind.Value)?.OwnedEntity is not { } target)
            return false;

        foreach (var item in AllContents(body))
        {
            if (TryComp<ImperialPhotoComponent>(item, out var photo) && photo.MobsSeen.Contains(target) && !photo.DeadSeen.Contains(target))
                return true;
        }

        return false;
    }

    private bool IsCarrying(EntityUid body, EntityUid item)
    {
        var parent = Transform(item).ParentUid;
        while (parent.IsValid())
        {
            if (parent == body)
                return true;
            parent = Transform(parent).ParentUid;
        }

        return false;
    }

    /// <summary>get_all_contents(): всё, что лежит в контейнерах тела, рекурсивно.</summary>
    private IEnumerable<EntityUid> AllContents(EntityUid uid)
    {
        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            yield break;

        foreach (var container in manager.Containers.Values)
        {
            foreach (var child in container.ContainedEntities)
            {
                yield return child;
                foreach (var nested in AllContents(child))
                    yield return nested;
            }
        }
    }

    #endregion

    #region Травма

    /// <summary>on_life(): раз в 2 секунды — смотрим ли на одержимость, настроение и таймер цели.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ImperialObsessedComponent, MindComponent>();
        while (query.MoveNext(out _, out var comp, out var mind))
        {
            if (now < comp.NextTick)
                continue;
            comp.NextTick = now + TickTime;

            if (mind.OwnedEntity is not { } owner || !_mobState.IsAlive(owner))
                continue;

            var obsession = comp.Obsession;
            if (Deleted(obsession) || _mobState.IsDead(obsession))
            {
                comp.Viewing = false;
                continue;
            }

            var ownerXform = Transform(owner);
            var targetXform = Transform(obsession);
            comp.Viewing = ownerXform.MapID == targetXform.MapID
                && (_transform.GetWorldPosition(ownerXform) - _transform.GetWorldPosition(targetXform)).Length() <= ViewRange
                && _examine.InRangeUnOccluded(owner, obsession, ViewRange);

            if (!comp.Viewing)
            {
                OutOfView(owner, comp);
                continue;
            }

            AddMood(owner, "creeping", obsession);
            comp.TotalTimeCreeping += TickTime;
            comp.TimeSpentAway = TimeSpan.Zero;
            if (TryComp<ImperialObsessedObjectiveComponent>(comp.SpendTimeObjective, out var spend) && spend.TimeLeft > TimeSpan.Zero)
                spend.TimeLeft -= TickTime;
        }
    }

    /// <summary>out_of_view(): после трёх минут вдали тоска становится невыносимой.</summary>
    private void OutOfView(EntityUid owner, ImperialObsessedComponent comp)
    {
        comp.TimeSpentAway += TickTime;
        AddMood(owner, comp.TimeSpentAway > SevereAway ? "notcreepingsevere" : "notcreeping", comp.Obsession);
    }

    private void AddMood(EntityUid owner, string id, EntityUid source)
    {
        var ev = new ImperialMoodAddEvent("creeping", id, source);
        RaiseLocalEvent(owner, ref ev);
    }

    /// <summary>on_hug(): COMSIG_CARBON_HELPED по одержимости.</summary>
    private void OnHugged(Entity<ImperialObsessionComponent> ent, ref InteractionSuccessEvent args)
    {
        if (!_mind.TryGetMind(args.User, out var mindId, out _) || !ent.Comp.ObsessedMinds.Contains(mindId)
            || !TryComp<ImperialObsessedComponent>(mindId, out var comp) || comp.Obsession != ent.Owner)
            return;

        comp.HugCount++;
    }

    /// <summary>
    /// handle_speech(): одержимость рядом — с шансом 25% начинаешь нервничать и заикаться на 6 секунд.
    /// (В BandaStation это вырезано, здесь — как в TG.)
    /// </summary>
    private void OnSpeech(Entity<ImperialObsessedSpeakerComponent> ent, ref AccentGetEvent args)
    {
        if (!TryComp<ImperialObsessedComponent>(ent.Comp.Mind, out var comp) || !comp.Viewing || !_random.Prob(ent.Comp.SpeechChance))
            return;

        if (!_status.HasStatusEffect(ent, SharedStutteringSystem.Stuttering))
        {
            _popup.PopupEntity(Loc.GetString("imperial-obsessed-stutter", ("name", comp.ObsessionName)), ent, ent, PopupType.SmallCaution);
            _stutter.DoStutter(ent, ent.Comp.SpeechTime, true);
        }
    }

    /// <summary>
    /// stare(): одержимый разглядывает свою цель — с шансом 50% она замечает пристальный взгляд.
    /// Маска (скрытое лицо) защищает от этого.
    /// </summary>
    private void OnStare(Entity<ImperialObsessionComponent> ent, ref ExaminedEvent args)
    {
        var examiner = args.Examiner;
        if (examiner == ent.Owner || !_mind.TryGetMind(examiner, out var mindId, out _) || !ent.Comp.ObsessedMinds.Contains(mindId))
            return;

        if (Identity.Entity(examiner, EntityManager) != examiner || !_random.Prob(ent.Comp.StareChance)
            || !_examine.InRangeUnOccluded(ent.Owner, examiner, ViewRange))
            return;

        var target = ent.Owner;
        var name = Identity.Name(examiner, EntityManager, target);
        _schedule.Schedule(ent.Comp.StareDelay, () =>
        {
            if (!Deleted(target))
                _popup.PopupEntity(Loc.GetString("imperial-obsessed-stare", ("name", name)), target, target, PopupType.MediumCaution);
        });
    }

    #endregion

    protected override void AppendRoundEndText(EntityUid uid,
        ImperialObsessedRuleComponent component,
        GameRuleComponent gameRule,
        ref RoundEndTextAppendEvent args)
    {
        base.AppendRoundEndText(uid, component, gameRule, ref args);

        foreach (var mindId in component.Obsessed)
        {
            if (!TryComp<ImperialObsessedComponent>(mindId, out var comp))
                continue;

            var name = MindName(mindId);
            args.AddLine(comp.TotalTimeCreeping > TimeSpan.Zero
                ? Loc.GetString("imperial-obsessed-roundend-creeping", ("name", name), ("minutes", (int) comp.TotalTimeCreeping.TotalMinutes),
                    ("seconds", comp.TotalTimeCreeping.Seconds), ("obsession", comp.ObsessionName))
                : Loc.GetString("imperial-obsessed-roundend-never", ("name", name)));
        }
    }
}
