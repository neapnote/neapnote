using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Analysis;

namespace Neapnote.Ui.Tests;

public class AnalysisServiceRegistrationTests : UiTestContext
{
    [Fact]
    public async Task The_analysis_service_is_registered_and_runs_on_empty_storage()
    {
        var run = await Services.GetRequiredService<AnalysisService>().RunAsync();

        Assert.False(run.Result.Progress.Unlocked);
        Assert.Equal(0, run.SkippedEntries);
        Assert.Same(run.Result, (await Services.GetRequiredService<AnalysisService>().RunAsync()).Result);
    }
}
