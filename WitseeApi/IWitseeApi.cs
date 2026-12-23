using Refit;
using WitseeCompanion.Models;

namespace WitseeCompanion;

public interface IWitseeApi
{
	[Get("/api/integrations/v1/bowling-sessions")]
	public Task<ItemsList<SessionDto>> GetSessions(
		[Authorize] string accessToken, CancellationToken cancellationToken = default,
		[AliasAs("cursor")] string? cursor = null);

	[Get("/api/integrations/v1/bowling-sessions/{sessionId}")]
	public Task<SessionDto> GetSessionById(long sessionId, [Authorize] string accessToken, CancellationToken cancellationToken = default);

	[Get("/api/integrations/v1/bowling-sessions/{sessionId}/throws")]
	public Task<ItemsList<ThrowDto>> GetThrowsBySessionId(
		long sessionId, [Authorize] string accessToken, CancellationToken cancellationToken = default,
		[AliasAs("cursor")] string? cursor = null);

	[Get("/api/integrations/v1/throws/{throwId}")]
	public Task<CalculationDto> GetCalculationByThrowId(
		long throwId, [Authorize] string accessToken, CancellationToken cancellationToken = default);

	[Get("/api/integrations/v1/throws/{throwId}/visualisation")]
	public Task<VisualizationDto> GetVisualizationByThrowId(
		long throwId, [Authorize] string accessToken, CancellationToken cancellationToken = default);
}
