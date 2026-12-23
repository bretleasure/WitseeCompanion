namespace WitseeCompanion.Models;

public sealed record SessionThrowList(IReadOnlyList<ThrowDto> Items, bool Partial);
