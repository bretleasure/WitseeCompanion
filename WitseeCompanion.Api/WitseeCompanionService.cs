using Mapster;
using WitseeCompanion.Models;

namespace WitseeCompanion.Api;

public class WitseeCompanionService(WitseeService witseeService)
{
	public async Task<List<Session>> GetSessions(string accessToken, CancellationToken cancellationToken = default)
	{
		var sessionDtos = await witseeService.GetSessions(accessToken, cancellationToken);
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
		var throwDtos = await witseeService.GetThrowsBySession(sessionId, accessToken, cancellationToken);
		var throws = throwDtos.Adapt<List<Throw>>();

		foreach (var item in throws)
		{
			item.Visualization = await witseeService.GetVisualizationByThrowId(item.Id, accessToken, cancellationToken);
		}

		return throws;
	}
}
