using WitseeCompanion.Api;
using Xunit;

namespace WitseeCompanion.Tests;

public class WitseeCompanionServiceTests : IClassFixture<WitseeCompanionServiceFixture>
{
	private readonly WitseeCompanionService _service;

	public WitseeCompanionServiceTests(WitseeCompanionServiceFixture fixture)
	{
		_service = fixture.Service;
	}

	[Fact]
	public async Task CanGetSessions()
	{
		var sessions = await _service.GetSessions();

		Assert.NotEmpty(sessions);
		Assert.All(sessions.SelectMany(session => session.Throws), item => Assert.NotNull(item.Visualization));
	}
}
