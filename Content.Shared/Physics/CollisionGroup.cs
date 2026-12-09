using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Serialization;

namespace Content.Shared.Physics;

/// <summary>
///     Defined collision groups for the physics system.
///     Mask is what it collides with when moving. Layer is what CollisionGroup it is part of.
/// </summary>
[Flags, PublicAPI]
[FlagsFor(typeof(CollisionLayer)), FlagsFor(typeof(CollisionMask))]
public enum CollisionGroup
{
    None               = 0,
    Opaque             = 1 << 0, // 1 Blocks light, can be hit by lasers
    Impassable         = 1 << 1, // 2 Walls, objects impassable by any means
    MidImpassable      = 1 << 2, // 4 Mobs, players, crabs, etc
    HighImpassable     = 1 << 3, // 8 Things on top of tables and things that block tall/large mobs.
    LowImpassable      = 1 << 4, // 16 For things that can fit under a table or squeeze under an airlock
    GhostImpassable    = 1 << 5, // 32 Things impassible by ghosts/observers, ie blessed tiles or forcefields
    BulletImpassable   = 1 << 6, // 64 Can be hit by bullets
    InteractImpassable = 1 << 7, // 128 Blocks interaction/InRangeUnobstructed
    // Y dis door passable when all the others impassable / collision.
    DoorPassable       = 1 << 8, // 256 Allows door to close over top, Like blast doors over conveyors for disposals rooms/cargo.
    BlobImpassable     = 1 << 9, // 512 Blocks everyone except blob allies. // Imperial Space

    MapGrid = MapGridHelpers.CollisionGroup, // Map grids, like shuttles. This is the actual grid itself, not the walls or other entities connected to the grid.

    // 32 possible groups
    // Why dis exist
    AllMask = -1,

    SingularityLayer = Opaque | Impassable | MidImpassable | HighImpassable | LowImpassable | BulletImpassable | InteractImpassable | DoorPassable,

    // Humanoids, etc.
    MobMask = Impassable | BlobImpassable | HighImpassable | MidImpassable | LowImpassable, // Imperial Space
    MobLayer = Opaque | BulletImpassable,
    // Mice, drones
    SmallMobMask = Impassable | BlobImpassable | LowImpassable, // Imperial Space
    SmallMobLayer = Opaque | BulletImpassable,
    // Birds/other small flyers
    FlyingMobMask = Impassable | BlobImpassable | HighImpassable, // Imperial Space
    FlyingMobLayer = Opaque | BulletImpassable,

    // Mechs
    LargeMobMask = Impassable | BlobImpassable | HighImpassable | MidImpassable | LowImpassable, // Imperial Space
    LargeMobLayer = Opaque | HighImpassable | MidImpassable | LowImpassable | BulletImpassable,

    // Machines, computers
    MachineMask = Impassable | BlobImpassable | MidImpassable | LowImpassable, // Imperial Space
    MachineLayer = Opaque | MidImpassable | LowImpassable | BulletImpassable,
    ConveyorMask = Impassable | BlobImpassable | MidImpassable | LowImpassable | DoorPassable, // Imperial Space

    // Crates
    CrateMask = Impassable | BlobImpassable | HighImpassable | LowImpassable, // Imperial Space

    // Tables that SmallMobs can go under
    TableMask = Impassable | BlobImpassable | MidImpassable, // Imperial Space
    TableLayer = MidImpassable,

    // Tabletop machines, windoors, firelocks
    TabletopMachineMask = Impassable | BlobImpassable | HighImpassable, // Imperial Space
    // Tabletop machines
    TabletopMachineLayer = Opaque | BulletImpassable,

    // Airlocks, windoors, firelocks
    GlassAirlockLayer = HighImpassable | MidImpassable | BulletImpassable | InteractImpassable,
    AirlockLayer = Opaque | GlassAirlockLayer,

    // Airlock assembly
    HumanoidBlockLayer = HighImpassable | MidImpassable,

    // Soap, spills
    SlipLayer = MidImpassable | LowImpassable,
    ItemMask = Impassable | BlobImpassable | HighImpassable, // Imperial Space
    ThrownItem = Impassable | BlobImpassable | HighImpassable | BulletImpassable, // Imperial Space
    WallLayer = Opaque | Impassable | HighImpassable | MidImpassable | LowImpassable | BulletImpassable | InteractImpassable,
    GlassLayer = Impassable | HighImpassable | MidImpassable | LowImpassable | BulletImpassable | InteractImpassable,
    HalfWallLayer = MidImpassable | LowImpassable,
    FlimsyLayer = Opaque | HighImpassable | MidImpassable | LowImpassable | InteractImpassable,

    // Allows people to interact past and target players inside of this
    SpecialWallLayer = Opaque | HighImpassable | MidImpassable | LowImpassable | BulletImpassable,

    // Statue, monument, airlock, window
    FullTileMask = Impassable | BlobImpassable | HighImpassable | MidImpassable | LowImpassable | InteractImpassable, // Imperial Space
    // FlyingMob can go past
    FullTileLayer = Opaque | HighImpassable | MidImpassable | LowImpassable | BulletImpassable | InteractImpassable,

    SubfloorMask = Impassable | BlobImpassable | LowImpassable, // Imperial Space

    // Imperial Space
    BlobTileLayer = Opaque | BlobImpassable | BulletImpassable | InteractImpassable // Imperial Space
}
