using Newtonsoft.Json;

namespace WitseeCompanion.Models;

public class ItemsList<T> where T : class
{
	[JsonProperty("items", Required = Required.Always)]
	public List<T> Items { get; set; } = [];

	[JsonProperty("nextCursor")]
	public string? NextCursor { get; set; }

	[JsonProperty("pageSize")]
	public int PageSize { get; set; }

	[JsonProperty("totalCount")]
	public long TotalCount { get; set; }
}
