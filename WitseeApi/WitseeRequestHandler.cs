namespace WitseeCompanion;

internal sealed class WitseeRequestHandler(Uri baseAddress) : DelegatingHandler
{
	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		if (request.RequestUri is not { IsAbsoluteUri: true } requestUri ||
		    Uri.Compare(baseAddress, requestUri, UriComponents.SchemeAndServer, UriFormat.SafeUnescaped,
			    StringComparison.OrdinalIgnoreCase) != 0)
		{
			throw new InvalidOperationException("Witsee requests must use the configured HTTPS origin.");
		}

		var authorization = request.Headers.Authorization;
		if (authorization is null || !string.Equals(authorization.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) ||
		    string.IsNullOrWhiteSpace(authorization.Parameter))
		{
			throw new InvalidOperationException("A Witsee API token is required.");
		}

		return base.SendAsync(request, cancellationToken);
	}
}
