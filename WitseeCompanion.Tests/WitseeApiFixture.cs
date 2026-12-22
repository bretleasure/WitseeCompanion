using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WitseeCompanion.Api;

namespace WitseeCompanion.Tests;

public sealed class WitseeApiFixture : IDisposable
{
	internal const string LiveTokenVariable = "WITSEE_LIVE_API_TOKEN";

	private readonly ConfigurationManager _configuration = new();
	private readonly ServiceProvider _services;

	public WitseeApiFixture()
	{
		_configuration.SetBasePath(AppContext.BaseDirectory)
			.AddJsonFile("appsettings.json")
			.AddJsonFile("appsettings.Local.json", optional: true);

		var services = new ServiceCollection();
		services.AddWitseeCompanion(_configuration);
		_services = services.BuildServiceProvider();
	}

	public string AccessToken => Environment.GetEnvironmentVariable(LiveTokenVariable)
		?? throw new InvalidOperationException($"Set {LiveTokenVariable} to run the live Witsee tests.");

	public WitseeService GetWitseeService() => _services.GetRequiredService<WitseeService>();

	public WitseeCompanionService GetWitseeCompanionService() => _services.GetRequiredService<WitseeCompanionService>();

	public void Dispose()
	{
		_services.Dispose();
		_configuration.Dispose();
	}
}
