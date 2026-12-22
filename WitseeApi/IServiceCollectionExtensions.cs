using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Polly;
using Refit;

namespace WitseeCompanion;

public static class IServiceCollectionExtensions
{
	public static IHttpClientBuilder AddWitsee(this IServiceCollection services, IConfiguration configuration)
	{
		var settings = configuration.GetSection("Witsee").Get<WitseeSettings>() ?? new WitseeSettings();

		if (!Uri.TryCreate(settings.BaseUrl, UriKind.Absolute, out var baseAddress) ||
		    baseAddress.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(baseAddress.Host) ||
		    !string.IsNullOrEmpty(baseAddress.UserInfo))
		{
			throw new InvalidOperationException("Witsee:BaseUrl must be an absolute HTTPS URL without user information.");
		}

		services.AddSingleton(settings);
		services.AddTransient<WitseeService>();

		var refitSettings = new RefitSettings
		{
			ContentSerializer = new NewtonsoftJsonContentSerializer(new JsonSerializerSettings
			{
				NullValueHandling = NullValueHandling.Ignore,
				Converters = { new StringEnumConverter() }
			})
		};

		return services.AddRefitClient<IWitseeApi>(refitSettings)
			.ConfigureHttpClient(client => client.BaseAddress = baseAddress)
			.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
			{
				AllowAutoRedirect = false,
				UseCookies = false
			})
			.AddHttpMessageHandler(() => new WitseeRequestHandler(baseAddress))
			.RedactLoggedHeaders(_ => true)
			.AddTransientHttpErrorPolicy(policyBuilder =>
				policyBuilder.WaitAndRetryAsync(3, _ => TimeSpan.FromMilliseconds(600)));
	}
}
