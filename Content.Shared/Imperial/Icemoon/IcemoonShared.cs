using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Icemoon;

/// <summary>thing_boss_phase_depleter/interact: перегрузка молекулярного ускорителя (1 секунда).</summary>
[Serializable, NetSerializable]
public sealed partial class IcemoonThingDepleterDoAfterEvent : SimpleDoAfterEvent;

/// <summary>ice/dig_hole: прорубить лунку во льду (5 секунд).</summary>
[Serializable, NetSerializable]
public sealed partial class IcemoonIceHoleDoAfterEvent : SimpleDoAfterEvent;
