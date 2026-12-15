using Refit;

namespace WitseeCompanion;

public class WitseeSettings
{
	public string BaseUrl { get; set; } = @"https://prod.witsee.com";
	public string WitseeApiToken { get; set; }
}
