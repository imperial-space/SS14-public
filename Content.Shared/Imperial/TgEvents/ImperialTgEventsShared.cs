using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.TgEvents;

/// <summary>radiation_leak/try_remove_radiation: 30 секунд работы инструментом, чтобы закрыть утечку.</summary>
[Serializable, NetSerializable]
public sealed partial class ImperialRadiationLeakFixDoAfterEvent : SimpleDoAfterEvent;
