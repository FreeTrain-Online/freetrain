using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

public sealed partial class SessionHost
{
    // The world's default departure bell (owner request, 25 December 2026; ExAV has only
    // the platform's own choice). It is a shared world rule, so only the Owner sets it,
    // like the bankruptcy amount. Platforms with a bell of their own keep it.
    private string? ConfigureDefaultBell(ParticipantContext participant, ConfigureDefaultBellCommand command)
    {
        if (participant.Role != ParticipantRole.Owner) return "notAuthorized";
        if (command.Expected == null || command.Bell == null) return "invalidInput";
        static DefinitionReference D(DefinitionRead d) => new(d.PackId, d.ContributionId, d.RecipeId);
        try
        {
            var state = mixedState;
            // Like the bankruptcy amount, setting it makes a terrain world a railway world.
            if (state == null && terrainState is {} terrain)
                state = RailwayState(WorldEpoch, terrain.World.Revision, TerrainProfile.ContentVersion);
            if (state?.World.Profile.Stations is not {} profile) return "operationUnavailable";
            if ((state.DefaultBell ?? profile.StandardBell) != D(command.Expected)) return "staleRevision";
            var after = state.WithDefaultBell(D(command.Bell));
            if (ReferenceEquals(after, state)) return null;
            MixedWire.ValidateTransition(state, after);
            mixedState = after; terrainState = null;
            return null;
        }
        catch (InvalidOperationException e) when (e.Message is "staleEpoch" or "staleRevision" or "operationUnavailable") { return e.Message; }
        catch (Exception e) when (e is ArgumentException or OverflowException or InvalidDataException or InvalidOperationException) { return Rejections.Code(e, "invalidInput"); }
    }
}
