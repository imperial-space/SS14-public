using Content.Shared.Imperial.CartridgeLoader.Cartridges;

namespace Content.Server.Imperial.CartridgeLoader.Cartridges;

/// <summary>
/// Contacts and chat counters of a NanoChat server before a sync pass, compared after the pass to tell whether it changed anything.
/// </summary>
/// <param name="Users">A copy of the server contacts.</param>
/// <param name="ChatCount">The number of chats on the server.</param>
/// <param name="NextChatId">The id of the next chat: it grows with every created chat.</param>
public readonly record struct NanoChatSyncSnapshot(NanoChatContact[] Users, int ChatCount, int NextChatId);
