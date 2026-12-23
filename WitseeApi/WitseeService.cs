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
		return (await GetSessionThrowList(sessionId, accessToken, cancellationToken)).Items;
	}

	public async Task<SessionThrowList> GetSessionThrowList(
		long sessionId, string accessToken, CancellationToken cancellationToken = default)
	{
		var items = new List<ThrowDto>();
		var seenIds = new HashSet<long>();
		var seenCursors = new HashSet<string>(StringComparer.Ordinal);
		string? cursor = null;
		long totalCount = 0;
		do
		{
			cancellationToken.ThrowIfCancellationRequested();
			var page = await ReadThrowPage(sessionId, accessToken, cursor, cancellationToken);
			foreach (var item in page.Items)
			{
				if (item.Id <= 0 || seenIds.Add(item.Id))
				{
					items.Add(item);
				}
			}

			totalCount = Math.Max(totalCount, page.TotalCount);
			cursor = page.NextCursor;
			if (string.IsNullOrEmpty(cursor))
			{
				return new SessionThrowList(items, totalCount > items.Count);
			}
		}
		while (seenCursors.Add(cursor));

		return new SessionThrowList(items, Partial: true);
	}

	public Task<ItemsList<ThrowDto>> GetThrowPage(
		long sessionId, string accessToken, CancellationToken cancellationToken = default)
	{
		return ReadThrowPage(sessionId, accessToken, null, cancellationToken);
	}

	private async Task<ItemsList<ThrowDto>> ReadThrowPage(
		long sessionId, string accessToken, string? cursor, CancellationToken cancellationToken)
	{
		var throws = await witseeApi.GetThrowsBySessionId(sessionId, accessToken, cancellationToken, cursor);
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
