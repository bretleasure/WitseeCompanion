using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Refit;
using WitseeCompanion.Api;
using WitseeCompanion.Models;
using Xunit;

namespace WitseeCompanion.Tests;

public class WitseeCompanionServiceTests
{
	private const string SessionsPath = "/api/integrations/v1/bowling-sessions";
	private const string ThrowsPath = "/api/integrations/v1/throws";
	private static readonly TimeSpan RequestWait = TimeSpan.FromSeconds(10);

	[Fact]
	public async Task ConcurrentExpandedSessionsKeepTheirOwnTokenIncludingRetries()
	{
		const string firstToken = "fake-first-bowler";
		const string secondToken = "fake-second-bowler";
		var bothListsRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var listRequests = 0;
		var firstThrowListRequests = 0;

		using var services = CreateServices(async (request, cancellationToken) =>
		{
			Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
			var token = request.Headers.Authorization?.Parameter;
			var path = request.RequestUri!.AbsolutePath;

			switch (path)
			{
				case SessionsPath:
					var sessionId = token switch
					{
						firstToken => 101,
						secondToken => 201,
						_ => throw new InvalidOperationException("Unexpected bearer credential in fake transport.")
					};

					if (Interlocked.Increment(ref listRequests) == 2)
					{
						bothListsRequested.TrySetResult();
					}

					await bothListsRequested.Task.WaitAsync(RequestWait, cancellationToken);
					return Json($$"""{"items":[{"id":{{sessionId}},"type":"practice-with-coach"}]}""");

				case $"{SessionsPath}/101/throws":
					Assert.Equal(firstToken, token);
					return Interlocked.Increment(ref firstThrowListRequests) == 1
						? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
						: Json("""{"items":[{"id":102}]}""");

				case $"{SessionsPath}/201/throws":
					Assert.Equal(secondToken, token);
					return Json("""{"items":[{"id":202}]}""");

				case $"{ThrowsPath}/102/visualisation":
					Assert.Equal(firstToken, token);
					return Json("""{"id":103,"values":[{"positionX":2.5}]}""");

				case $"{ThrowsPath}/202/visualisation":
					Assert.Equal(secondToken, token);
					return Json("""{"id":203,"values":[{"positionX":3.5}]}""");

				default:
					throw new InvalidOperationException($"Unexpected Witsee test route {path}.");
			}
		});

		var service = services.GetRequiredService<WitseeCompanionService>();
		var results = await Task.WhenAll(service.GetSessions(firstToken), service.GetSessions(secondToken));

		var firstSession = Assert.Single(results[0]);
		Assert.Equal(101, firstSession.Id);
		Assert.Equal(BowlingSessionType.PracticeWithCoach, firstSession.Type);
		var firstThrow = Assert.Single(firstSession.Throws);
		Assert.Equal(102, firstThrow.Id);
		Assert.Equal(2.5, Assert.Single(firstThrow.Visualization.Values).PositionX);
		var secondSession = Assert.Single(results[1]);
		Assert.Equal(201, secondSession.Id);
		var secondThrow = Assert.Single(secondSession.Throws);
		Assert.Equal(202, secondThrow.Id);
		Assert.Equal(3.5, Assert.Single(secondThrow.Visualization.Values).PositionX);
		Assert.Equal(2, firstThrowListRequests);
	}

	[Fact]
	public async Task ExpandedSessionsFollowCursorsAndPreserveMissingMeasurements()
	{
		using var services = CreateServices((request, _) => Task.FromResult(request.RequestUri!.PathAndQuery switch
		{
			SessionsPath => Json("""{"items":[{"id":101}],"nextCursor":"older"}"""),
			SessionsPath + "?cursor=older" => Json("""{"items":[{"id":101},{"id":102}]}"""),
			SessionsPath + "/101/throws" => Json("""{"items":[]}"""),
			SessionsPath + "/102/throws" => Json("""{"items":[{"id":201,"axisTilt":0}]}"""),
			ThrowsPath + "/201/visualisation" => Json("""{"id":301}"""),
			_ => throw new InvalidOperationException("Unexpected Witsee request.")
		}));

		var service = services.GetRequiredService<WitseeCompanionService>();
		var sessions = await service.GetSessions("fake-bowler");

		Assert.Equal([101L, 102L], sessions.Select(session => session.Id));
		Assert.False(sessions[1].ShouldSerializeOilPatternLength());
		var item = Assert.Single(sessions[1].Throws);
		Assert.Equal(0, item.ReportedAxisTilt);
		Assert.Null(item.ReportedReleaseRpm);
	}

	[Fact]
	public async Task FailedContinuationKeepsEarlierItemsUnlessAccessWasRejected()
	{
		var status = HttpStatusCode.TooManyRequests;
		using var services = CreateServices((request, _) => Task.FromResult(request.RequestUri!.PathAndQuery switch
		{
			SessionsPath => Json("""{"items":[{"id":101}],"nextCursor":"older"}"""),
			SessionsPath + "?cursor=older" => new HttpResponseMessage(status) { RequestMessage = request },
			_ => throw new InvalidOperationException("Unexpected Witsee request.")
		}));
		var service = services.GetRequiredService<WitseeCompanionService>();

		var result = await service.GetSessionSummaryList("fake-bowler");
		Assert.True(result.Partial);
		Assert.Equal(101, Assert.Single(result.Items).Id);

		status = HttpStatusCode.Forbidden;
		var failure = await Assert.ThrowsAsync<ApiException>(() => service.GetSessionSummaryList("fake-bowler"));
		Assert.Equal(status, failure.StatusCode);
	}

	[Fact]
	public async Task MissingTokenStopsBeforeTheTransport()
	{
		using var services = CreateServices((_, _) => throw new InvalidOperationException("Transport must not run."));
		var service = services.GetRequiredService<WitseeCompanionService>();

		var failure = await Assert.ThrowsAsync<ApiRequestException>(() => service.GetSessions(string.Empty));
		Assert.Equal("A Witsee API token is required.", Assert.IsType<InvalidOperationException>(failure.InnerException).Message);
	}

	[Fact]
	public async Task AClientOverrideCannotSendCredentialsToAnotherOrigin()
	{
		using var services = CreateServices((_, _) => throw new InvalidOperationException("Transport must not run."),
			client => client.BaseAddress = new Uri("https://another.example"));
		var service = services.GetRequiredService<WitseeCompanionService>();

		var failure = await Assert.ThrowsAsync<ApiRequestException>(() => service.GetSessions("fake-bowler"));
		Assert.Equal("Witsee requests must use the configured HTTPS origin.", Assert.IsType<InvalidOperationException>(failure.InnerException).Message);
	}

	[Fact]
	public async Task CancellationReachesTheNestedThrowsRequest()
	{
		var throwsRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		using var services = CreateServices(async (request, cancellationToken) =>
		{
			if (request.RequestUri!.AbsolutePath == SessionsPath)
			{
				return Json("""{"items":[{"id":101}]}""");
			}

			Assert.Equal($"{SessionsPath}/101/throws", request.RequestUri.AbsolutePath);
			if (request.RequestUri.Query.Length == 0)
			{
				return Json("""{"items":[{"id":102}],"nextCursor":"more"}""");
			}
			throwsRequested.TrySetResult();
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
			throw new InvalidOperationException("The test transport was expected to be canceled.");
		});

		using var cancellation = new CancellationTokenSource();
		var service = services.GetRequiredService<WitseeCompanionService>();
		var operation = service.GetSessions("fake-bowler", cancellation.Token);

		await throwsRequested.Task.WaitAsync(RequestWait);
		await cancellation.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(RequestWait));
	}

	private static ServiceProvider CreateServices(
		Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync,
		Action<HttpClient>? configureClient = null)
	{
		var services = new ServiceCollection();
		var configuration = new ConfigurationBuilder().Build();
		var client = services.AddWitseeCompanion(configuration)
			.ConfigurePrimaryHttpMessageHandler(() => new FakeTransport(sendAsync));

		if (configureClient is not null)
		{
			client.ConfigureHttpClient(configureClient);
		}

		return services.BuildServiceProvider();
	}

	private static HttpResponseMessage Json(string body)
	{
		return new HttpResponseMessage(HttpStatusCode.OK)
		{
			Content = new StringContent(body, Encoding.UTF8, "application/json")
		};
	}

	private sealed class FakeTransport(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync)
		: HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			return sendAsync(request, cancellationToken);
		}
	}
}
