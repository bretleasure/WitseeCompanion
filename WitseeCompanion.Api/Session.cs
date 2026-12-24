using WitseeCompanion.Models;

namespace WitseeCompanion.Api;

public class Session : SessionDto
{
	public List<Throw> Throws { get; set; } = [];
}
