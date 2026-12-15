using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Refit;
using Polly;

namespace WitseeCompanion;

public static class IServiceCollectionExtensions
{
	public static void AddWitsee(this IServiceCollection services, IConfiguration configuration)
	{
		var settings = configuration.GetSection("Witsee").Get<WitseeSettings>() ?? new WitseeSettings();

		services.AddSingleton(settings);
		services.TryAddTransient<WitseeAccessTokenHandler>();
		services.AddTransient<WitseeService>();

		var refitSettings = new RefitSettings
		{
			ContentSerializer = new NewtonsoftJsonContentSerializer(new JsonSerializerSettings
			{
				NullValueHandling = NullValueHandling.Ignore,
				Converters = { new StringEnumConverter() }
			})
		};
		services.AddRefitClient<IWitseeApi>(refitSettings)
			.AddHttpMessageHandler<WitseeAccessTokenHandler>()
			.ConfigureHttpClient((sp, client) =>
			{
				client.BaseAddress = new Uri(settings.BaseUrl);

				// Can do other things here like set a timeout if that becomes a problem
			})
			.AddTransientHttpErrorPolicy(policyBuilder =>
				policyBuilder.WaitAndRetryAsync(3, retryNumber => TimeSpan.FromMilliseconds(600)));
	}
}