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
		return itemsList.items;
	}

	public async Task<IEnumerable<SessionDto>> GetSessions()
	{
		return GetItems<SessionDto>(await _witseeApi.GetSessions());
	}
	
	public async Task<SessionDto> GetSessionById(int sessionId)
	{
		return await _witseeApi.GetSessionById(sessionId);
	}
	
	public async Task<IEnumerable<ThrowDto>> GetThrowsBySession(int sessionId)
	{
		return GetItems<ThrowDto>(await _witseeApi.GetThrowsBySessionId(sessionId));
	}
	
	public async Task<CalculationDto> GetCalculationByThrowId(int throwId)
	{
		return await _witseeApi.GetCalculationByThrowId(throwId);
	}
	
	public async Task<VisualizationDto> GetVisualizationByThrowId(int throwId)
	{
		return await _witseeApi.GetVisualizationByThrowId(throwId);
	}
}