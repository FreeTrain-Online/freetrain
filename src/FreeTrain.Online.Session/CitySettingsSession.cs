using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

public sealed partial class SessionHost
{
    // P7-28 DevelopConfigure Apply. The eleven values and the two switches are shared world rules,
    // so only the Owner applies them, like the playback rate and saves.
    private string? ConfigureCitySettings(ParticipantContext participant, ConfigureCitySettingsCommand command,
        out Dictionary<string, string>? arguments)
    {
        arguments = null;
        if (participant.Role != ParticipantRole.Owner) return "notAuthorized";
        try
        {
            var state = mixedState;
            if (state == null && terrainState is {} terrain)
                state = RailwayState(WorldEpoch, terrain.World.Revision, TerrainProfile.ContentVersion);
            if (state == null || state.World.Profile.City == null) return "operationUnavailable";
            var after = CitySettings.Apply(state, Candidate(command.Expected), Candidate(command.Settings));
            if (!ReferenceEquals(after, state)) MixedWire.ValidateTransition(state, after);
            mixedState = after; if (!ReferenceEquals(after, state)) terrainState = null;
            return null;
        }
        catch (CitySettingsRejectedException e)
        {
            arguments = new() { ["reason"] = e.Issues[0].Reason,
                ["fields"] = string.Join(",", e.Issues.SelectMany(i => i.Fields).Distinct()) };
            return "invalidInput";
        }
        catch (InvalidOperationException e) when (e.Message is "staleEpoch" or "staleRevision" or "operationUnavailable") { return e.Message; }
        catch (CityConsumerUnavailableException) { return "operationUnavailable"; }
        catch (Exception e) when (e is ArgumentException or OverflowException or InvalidDataException or InvalidOperationException) { return Rejections.Code(e,"invalidInput"); }
    }
    private static CitySettingsCandidate Candidate(CitySettingsValuesRead v) => new(v.LandPriceScale, v.MaximumPricePower,
        v.StrengthDiffusion, v.ReplacementFactor, v.PopulationScale, v.PopulationPower, v.Alpha, v.UpdateFrequencyHours,
        v.LandValuePower, v.Diffusion, v.BareConductivity, v.GrowthEnabled ?? true, v.CityRoads ?? false, v.BalancedGrowth ?? false);
}
