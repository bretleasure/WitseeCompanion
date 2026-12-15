
using Mapster;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WitseeCompanion.Models;

namespace WitseeCompanion.Api;

public class WitseeCompanionService
{
	private readonly WitseeService _witseeService;
	
	public WitseeCompanionService()
	{
		var config = new ConfigurationManager();
		config.SetBasePath(AppContext.BaseDirectory)
			.AddJsonFile("appsettings.json")
			.AddJsonFile("appsettings.Local.json", optional: true);
		
		var services = new ServiceCollection();
		services.AddSingleton<IConfiguration>(config);

		services.AddWitsee(config);
		
		var provider = services.BuildServiceProvider();
		_witseeService = provider.GetService<WitseeService>() ?? throw new InvalidOperationException();
	}

	public async Task<List<Session>> GetSessions()
	{
		var sessionDtos = await _witseeService.GetSessions();
		var sessions = await Task.WhenAll(sessionDtos.Select(BuildSession));
		return sessions.ToList();
	}

	private async Task<Session> BuildSession(SessionDto sessionDto)
	{
		var session = sessionDto.Adapt<Session>();
		session.Throws = await GetThrows(session.Id);
		return session;
	}

	private async Task<List<Throw>> GetThrows(long sessionId)
	{
		var throwDtos = await _witseeService.GetThrowsBySession(sessionId);
		var throws = throwDtos.Adapt<List<Throw>>();
		
		foreach (var item in throws)
		{
			item.Visualization = await _witseeService.GetVisualizationByThrowId(item.Id);
		}
		
		return throws;
	}
}
