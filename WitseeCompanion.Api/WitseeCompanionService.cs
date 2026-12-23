using Mapster;
using WitseeCompanion.Models;

namespace WitseeCompanion.Api;

public class WitseeCompanionService(WitseeService witseeService)
{
	public Task<IEnumerable<SessionDto>> GetSessionSummaries(string accessToken, CancellationToken cancellationToken = default)
	{
		return witseeService.GetSessions(accessToken, cancellationToken);
	}

	public Task<ItemsList<SessionDto>> GetSessionSummaryPage(string accessToken, CancellationToken cancellationToken = default)
	{
		return witseeService.GetSessionPage(accessToken, cancellationToken);
	}

	public Task<SessionList> GetSessionSummaryList(string accessToken, CancellationToken cancellationToken = default)
	{
		return witseeService.GetSessionList(accessToken, cancellationToken);
	}

	public Task<ItemsList<ThrowDto>> GetSessionThrowPage(
		long sessionId, string accessToken, CancellationToken cancellationToken = default)
	{
		return witseeService.GetThrowPage(sessionId, accessToken, cancellationToken);
	}

	public Task<SessionThrowList> GetSessionThrowList(
		long sessionId, string accessToken, CancellationToken cancellationToken = default)
	{
		return witseeService.GetSessionThrowList(sessionId, accessToken, cancellationToken);
	}

	public Task<SessionDto> GetSessionSummary(long sessionId, string accessToken, CancellationToken cancellationToken = default)
	{
		return witseeService.GetSessionById(sessionId, accessToken, cancellationToken);
	}

	public Task<IEnumerable<ThrowDto>> GetSessionThrows(
		long sessionId, string accessToken, CancellationToken cancellationToken = default)
	{
		return witseeService.GetThrowsBySession(sessionId, accessToken, cancellationToken);
	}

	public Task<CalculationDto> GetThrowCalculation(
		long throwId, string accessToken, CancellationToken cancellationToken = default)
	{
		return witseeService.GetCalculationByThrowId(throwId, accessToken, cancellationToken);
	}

	public Task<VisualizationDto> GetThrowVisualization(
		long throwId, string accessToken, CancellationToken cancellationToken = default)
	{
		return witseeService.GetVisualizationByThrowId(throwId, accessToken, cancellationToken);
	}

	public async Task<List<Session>> GetSessions(string accessToken, CancellationToken cancellationToken = default)
	{
		var sessionDtos = await GetSessionSummaries(accessToken, cancellationToken);
		var sessions = await Task.WhenAll(sessionDtos.Select(session => BuildSession(session, accessToken, cancellationToken)));
		return sessions.ToList();
	}

	private async Task<Session> BuildSession(SessionDto sessionDto, string accessToken, CancellationToken cancellationToken)
	{
		var session = sessionDto.Adapt<Session>();
		session.Throws = await GetThrows(session.Id, accessToken, cancellationToken);
		return session;
	}

	private async Task<List<Throw>> GetThrows(long sessionId, string accessToken, CancellationToken cancellationToken)
	{
		var throwDtos = await GetSessionThrows(sessionId, accessToken, cancellationToken);
		var throws = throwDtos.Adapt<List<Throw>>();

		foreach (var item in throws)
		{
			item.Visualization = await GetThrowVisualization(item.Id, accessToken, cancellationToken);
		}

		return throws;
	}
}
