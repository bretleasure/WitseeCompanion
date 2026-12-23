namespace WitseeCompanion.Models;

public sealed record SessionList(IReadOnlyList<SessionDto> Items, bool Partial);
