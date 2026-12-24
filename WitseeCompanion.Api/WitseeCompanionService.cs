using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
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
		var summaries = await GetSessionSummaryList(accessToken, cancellationToken);
		var sessions = new Session[summaries.Items.Count];
		var options = new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken };
		await Parallel.ForEachAsync(Enumerable.Range(0, sessions.Length), options, async (index, token) =>
		{
			sessions[index] = await BuildSession(summaries.Items[index], accessToken, token);
		});
		return [.. sessions];
	}

	private async Task<Session> BuildSession(SessionDto sessionDto, string accessToken, CancellationToken cancellationToken)
	{
		var session = new Session();
		CopyReportedFields(sessionDto, session);
		var throws = await GetSessionThrows(session.Id, accessToken, cancellationToken);
		foreach (var item in throws)
		{
			var visualization = await GetThrowVisualization(item.Id, accessToken, cancellationToken)
				?? throw new InvalidDataException("Witsee returned an empty throw visualization.");
			var expanded = new Throw { Visualization = visualization };
			CopyReportedFields(item, expanded);
			session.Throws.Add(expanded);
		}

		return session;
	}

	private static void CopyReportedFields<T>(T source, T destination) where T : class
	{
		// The DTOs' ShouldSerialize methods distinguish missing measurements from measured zeroes.
		using var reader = JObject.FromObject(source).CreateReader();
		JsonSerializer.CreateDefault().Populate(reader, destination);
	}
}
