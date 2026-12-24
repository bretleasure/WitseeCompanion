using WitseeCompanion.Models;

namespace WitseeCompanion.Api;

public class Throw : ThrowDto
{
	public required VisualizationDto Visualization { get; set; }
}
