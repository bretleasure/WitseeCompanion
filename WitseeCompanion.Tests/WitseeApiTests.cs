using Xunit;

namespace WitseeCompanion.Tests;

public class WitseeApiTests : IClassFixture<WitseeApiFixture>
{
	private readonly WitseeApiFixture _fixture;
	private readonly WitseeService _witseeService;

	public WitseeApiTests(WitseeApiFixture fixture)
	{
		_fixture = fixture;
		_witseeService = _fixture.GetWitseeService();
	}

	[Fact]
	public async Task CanGetSessions()
	{
		var sessions = await _witseeService.GetSessions();
		Assert.NotNull(sessions);
	}
	
	[Fact]
	public async Task CanGetSessionById()
	{
		var session = await _witseeService.GetSessionById(19210);
		Assert.NotNull(session);
	}

	[Fact]
	public async Task CanGetThrowsBySession()
	{
		var throws = await _witseeService.GetThrowsBySession(19210);
		Assert.NotEmpty(throws);
	}

	[Fact]
	public async Task CanGetThrowCalculations()
	{
		var metrics = await _witseeService.GetCalculationByThrowId(412135);
		Assert.NotNull(metrics);
	}
	
	[Fact]
	public async Task CanGetThrowVisualization()
	{
		var metrics = await _witseeService.GetVisualizationByThrowId(412135);
		Assert.NotNull(metrics);
	}
}