using Refit;
using WitseeCompanion.Models;

namespace WitseeCompanion;

public interface IWitseeApi
{
	[Get("/api/integrations/v1/bowling-sessions")]
	public Task<ItemsList<SessionDto>> GetSessions();

	[Get("/api/integrations/v1/bowling-sessions/{sessionId}")]
	public Task<SessionDto> GetSessionById(long sessionId);

	[Get("/api/integrations/v1/bowling-sessions/{sessionId}/throws")]
	public Task<ItemsList<ThrowDto>> GetThrowsBySessionId(long sessionId);
	
	[Get("/api/integrations/v1/throws/{throwId}")]
	public Task<CalculationDto> GetCalculationByThrowId(long throwId);
	
	[Get("/api/integrations/v1/throws/{throwId}/visualisation")]
	public Task<VisualizationDto> GetVisualizationByThrowId(long throwId);
}