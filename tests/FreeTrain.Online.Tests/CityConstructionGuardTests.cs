using Xunit;
using M = FreeTrain.Online.Tests.MixedCityScenarioTests;

namespace FreeTrain.Online.Tests;

// The seeded city of MixedCityScenarioTests must play out exactly as before: random draws, callback order,
// registrations, revisions and accounts included. That scenario itself proves that a copy reopened at every
// milestone continues with identical bytes.
[Trait("Category", "StateDigests")]
public class CityConstructionGuardTests
{
    [Fact]
    public async Task P7_29_trace_milestones_keep_their_state()
    {
        var trace = await M.Traced.Value;
        Assert.Equal(["constructed", "fixed-complete", "variable-complete", "rotation", "site", "completed", "horizon"],
            trace.Milestones.Select(m => m.Name));
        Assert.All(trace.Milestones, m => StateDigests.Check("city/" + m.Name, m.Save));
    }
}
