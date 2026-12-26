using System.Net;
using Refit;
using WitseeCompanion.Models;

namespace WitseeCompanion;

public class WitseeService(IWitseeApi witseeApi)
{
	public async Task<IEnumerable<SessionDto>> GetSessions(string accessToken, CancellationToken cancellationToken = default)
	{
		return (await GetSessionPage(accessToken, cancellationToken)).Items;
	}

	public Task<ItemsList<SessionDto>> GetSessionPage(string accessToken, CancellationToken cancellationToken = default)
	{
		return ReadSessionPage(accessToken, null, cancellationToken);
	}

	public async Task<SessionList> GetSessionList(string accessToken, CancellationToken cancellationToken = default)
	{
		var (items, partial) = await ReadList(
			cursor => ReadSessionPage(accessToken, cursor, cancellationToken), session => session.Id, cancellationToken);
		return new SessionList(items, partial);
	}

	private async Task<ItemsList<SessionDto>> ReadSessionPage(
		string accessToken, string? cursor, CancellationToken cancellationToken)
	{
		var sessions = await witseeApi.GetSessions(accessToken, cancellationToken, cursor);
		return ValidatePage(sessions);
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
		var (items, partial) = await ReadList(
			cursor => ReadThrowPage(sessionId, accessToken, cursor, cancellationToken), item => item.Id, cancellationToken,
			allowCompleteOnRepeatedCursor: true);
		return new SessionThrowList(items, partial);
	}

	private static async Task<(IReadOnlyList<T> Items, bool Partial)> ReadList<T>(
		Func<string?, Task<ItemsList<T>>> readPage, Func<T, long> getId, CancellationToken cancellationToken,
		bool allowCompleteOnRepeatedCursor = false)
		where T : class
	{
		var items = new List<T>();
		var seenIds = new HashSet<long>();
		var seenCursors = new HashSet<string>(StringComparer.Ordinal);
		string? cursor = null;
		long totalCount = 0;
		do
		{
			cancellationToken.ThrowIfCancellationRequested();
			ItemsList<T> page;
			try
			{
				page = await readPage(cursor);
			}
			catch (Exception error) when (cursor is not null && IsPageFailure(error))
			{
				cancellationToken.ThrowIfCancellationRequested();
				return (items, true);
			}
			foreach (var item in page.Items)
			{
				var id = getId(item);
				if (id <= 0 || seenIds.Add(id))
				{
					items.Add(item);
				}
			}

			totalCount = Math.Max(totalCount, page.TotalCount);
			cursor = page.NextCursor;
			if (string.IsNullOrEmpty(cursor))
			{
				return (items, totalCount > items.Count);
			}
		}
		while (seenCursors.Add(cursor));

		// Witsee can repeat the last throw cursor after returning the full list.
		var complete = allowCompleteOnRepeatedCursor && totalCount > 0 && seenIds.Count >= totalCount;
		return (items, !complete);
	}

	private static bool IsPageFailure(Exception error) => error switch
	{
		ApiException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => false,
		ApiExceptionBase or InvalidDataException or OperationCanceledException or HttpRequestException => true,
		_ => false
	};

	public Task<ItemsList<ThrowDto>> GetThrowPage(
		long sessionId, string accessToken, CancellationToken cancellationToken = default)
	{
		return ReadThrowPage(sessionId, accessToken, null, cancellationToken);
	}

	private async Task<ItemsList<ThrowDto>> ReadThrowPage(
		long sessionId, string accessToken, string? cursor, CancellationToken cancellationToken)
	{
		var throws = await witseeApi.GetThrowsBySessionId(sessionId, accessToken, cancellationToken, cursor);
		return ValidatePage(throws);
	}

	private static ItemsList<T> ValidatePage<T>(ItemsList<T>? page) where T : class
	{
		if (page?.Items is null || page.Items.Any(item => item is null))
		{
			throw new InvalidDataException("Witsee returned an invalid list.");
		}

		return page;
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
