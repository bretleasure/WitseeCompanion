using Xunit;

namespace WitseeCompanion.Tests;

public sealed class LiveWitseeFactAttribute : FactAttribute
{
	public LiveWitseeFactAttribute()
	{
		if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(WitseeApiFixture.LiveTokenVariable)))
		{
			Skip = $"Set {WitseeApiFixture.LiveTokenVariable} to run the live Witsee tests.";
		}
	}
}
