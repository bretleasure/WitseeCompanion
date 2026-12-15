using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace WitseeCompanion;

public class WitseeAccessTokenHandler : DelegatingHandler
{
	private readonly WitseeSettings _settings;
	private readonly IConfiguration _configuration;
	private readonly ILogger<WitseeAccessTokenHandler> _logger;

	public WitseeAccessTokenHandler(WitseeSettings settings, IConfiguration configuration, ILogger<WitseeAccessTokenHandler> logger)
	{
		_settings = settings;
		_configuration = configuration;
		_logger = logger;
	}
	
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		var token = _settings.WitseeApiToken;

		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		return await base.SendAsync(request, cancellationToken);
	}
}