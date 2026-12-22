using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace WitseeCompanion.Api;

public static class ServiceCollectionExtensions
{
	public static IHttpClientBuilder AddWitseeCompanion(this IServiceCollection services, IConfiguration configuration)
	{
		services.AddTransient<WitseeCompanionService>();
		return services.AddWitsee(configuration);
	}
}
