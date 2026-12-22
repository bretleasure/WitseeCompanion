using Xunit;

namespace WitseeCompanion.Tests;

public class WitseeApiTests : IClassFixture<WitseeApiFixture>
{
	private readonly WitseeApiFixture _fixture;
	private readonly WitseeService _witseeService;

	public WitseeApiTests(WitseeApiFixture fixture)
	{
		_fixture = fixture;
		_witseeService = fixture.GetWitseeService();
	}

	[LiveWitseeFact]
	public async Task CanGetSessions()
	{
		var sessions = await _witseeService.GetSessions(_fixture.AccessToken);
		Assert.NotNull(sessions);
	}

	[LiveWitseeFact]
	public async Task CanGetSessionById()
	{
		var session = await _witseeService.GetSessionById(19210, _fixture.AccessToken);
		Assert.NotNull(session);
	}

	[LiveWitseeFact]
	public async Task CanGetThrowsBySession()
	{
		var throws = await _witseeService.GetThrowsBySession(19210, _fixture.AccessToken);
		Assert.NotEmpty(throws);
	}

	[LiveWitseeFact]
	public async Task CanGetThrowCalculations()
	{
		var metrics = await _witseeService.GetCalculationByThrowId(412135, _fixture.AccessToken);
		Assert.NotNull(metrics);
	}

	[LiveWitseeFact]
	public async Task CanGetThrowVisualization()
	{
		var metrics = await _witseeService.GetVisualizationByThrowId(412135, _fixture.AccessToken);
		Assert.NotNull(metrics);
	}

	[LiveWitseeFact]
	public async Task CanGetExpandedSessions()
	{
		var service = _fixture.GetWitseeCompanionService();
		var sessions = await service.GetSessions(_fixture.AccessToken);
		Assert.NotEmpty(sessions);
		Assert.All(sessions.SelectMany(session => session.Throws), item => Assert.NotNull(item.Visualization));
	}
}
