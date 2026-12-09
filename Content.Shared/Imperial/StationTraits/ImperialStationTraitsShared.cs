using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.StationTraits;

/// <summary>Заварить трещину слабого места (welder_act у /obj/effect/weakpoint).</summary>
[Serializable, NetSerializable]
public sealed partial class ImperialWeakpointSealDoAfterEvent : SimpleDoAfterEvent;
