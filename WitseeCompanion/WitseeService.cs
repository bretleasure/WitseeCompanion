using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using WitseeCompanion.Models;

namespace WitseeCompanion;

public class WitseeService
{
	private readonly IWitseeApi _witseeApi;

	public WitseeService(IWitseeApi witseeApi)
	{
		_witseeApi = witseeApi;
	}
	
	private List<T> GetItems<T>(ItemsList<T> itemsList) where T : class
	{
		return itemsList.Items;
	}

	public async Task<IEnumerable<SessionDto>> GetSessions()
	{
		return GetItems<SessionDto>(await _witseeApi.GetSessions());
	}
	
	public async Task<SessionDto> GetSessionById(long sessionId)
	{
		return await _witseeApi.GetSessionById(sessionId);
	}
	
	public async Task<IEnumerable<ThrowDto>> GetThrowsBySession(long sessionId)
	{
		return GetItems<ThrowDto>(await _witseeApi.GetThrowsBySessionId(sessionId));
	}
	
	public async Task<CalculationDto> GetCalculationByThrowId(long throwId)
	{
		return await _witseeApi.GetCalculationByThrowId(throwId);
	}
	
	public async Task<VisualizationDto> GetVisualizationByThrowId(long throwId)
	{
		return await _witseeApi.GetVisualizationByThrowId(throwId);
	}
}