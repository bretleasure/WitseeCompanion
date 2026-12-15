namespace WitseeCompanion.Models;

public class ItemsList<T> where T : class
{
	public List<T> items { get; set; }
	public object nextCursor { get; set; }
	public object pageSize { get; set; }
	public object totalCount { get; set; }
}