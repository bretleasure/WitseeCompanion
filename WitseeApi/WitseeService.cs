using WitseeCompanion.Models;

namespace WitseeCompanion;

public class WitseeService(IWitseeApi witseeApi)
{
	public async Task<IEnumerable<SessionDto>> GetSessions(string accessToken, CancellationToken cancellationToken = default)
	{
		return (await GetSessionPage(accessToken, cancellationToken)).Items;
	}

	public async Task<ItemsList<SessionDto>> GetSessionPage(string accessToken, CancellationToken cancellationToken = default)
	{
		var sessions = await witseeApi.GetSessions(accessToken, cancellationToken);
		return sessions?.Items is not null ? sessions : throw new InvalidDataException("Witsee returned an invalid session list.");
	}

	public Task<SessionDto> GetSessionById(long sessionId, string accessToken, CancellationToken cancellationToken = default)
	{
		return witseeApi.GetSessionById(sessionId, accessToken, cancellationToken);
	}

	public async Task<IEnumerable<ThrowDto>> GetThrowsBySession(
		long sessionId, string accessToken, CancellationToken cancellationToken = default)
	{
		return (await GetThrowPage(sessionId, accessToken, cancellationToken)).Items;
	}

	public async Task<ItemsList<ThrowDto>> GetThrowPage(
		long sessionId, string accessToken, CancellationToken cancellationToken = default)
	{
		var throws = await witseeApi.GetThrowsBySessionId(sessionId, accessToken, cancellationToken);
		return throws?.Items is not null ? throws : throw new InvalidDataException("Witsee returned an invalid throw list.");
	}

	public Task<CalculationDto> GetCalculationByThrowId(
		long throwId, string accessToken, CancellationToken cancellationToken = default)
	{
		return witseeApi.GetCalculationByThrowId(throwId, accessToken, cancellationToken);
	}

	public Task<VisualizationDto> GetVisualizationByThrowId(
		long throwId, string accessToken, CancellationToken cancellationToken = default)
	{
		return witseeApi.GetVisualizationByThrowId(throwId, accessToken, cancellationToken);
	}
}
