using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace WitseeCompanion.Tests;

public sealed class WitseeApiFixture : IDisposable
{
	private readonly ConfigurationManager _configuration = new();

	public IConfiguration Configuration => _configuration;
	public ServiceProvider Services { get; }

	public WitseeApiFixture()
	{
		_configuration.SetBasePath(AppContext.BaseDirectory)
			.AddJsonFile("appsettings.json")
			.AddJsonFile("appsettings.Local.json", optional: true);

		var services = new ServiceCollection();
		services.AddSingleton(Configuration);
		services.AddWitsee(Configuration);
		services.AddTransient<WitseeService>();

		Services = services.BuildServiceProvider();
	}

	public WitseeService GetWitseeService() => Services.GetRequiredService<WitseeService>();

	public void Dispose()
	{
		Services.Dispose();
		_configuration.Dispose();
	}
}