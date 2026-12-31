using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

public sealed partial class SessionHost
{
    // The world's name, author and description (owner request, 31 December 2026). They
    // belong to the shared world, so only the Owner changes them, all three at once and
    // against the values shown. Nothing of the world itself changes.
    private string? ConfigureWorldInfo(ParticipantContext participant, ConfigureWorldInfoCommand command)
    {
        if (participant.Role != ParticipantRole.Owner) return "notAuthorized";
        if (command.Expected?.Name == null || command.Info?.Name == null) return "invalidInput";
        if ((mixedState?.World.Terrain ?? terrainState?.World)?.Info is not {} current) return "operationUnavailable";
        if (TerrainWire.Info(current) != command.Expected) return "staleRevision";
        try
        {
            var info = WorldInfo.Entered(command.Info.Name, command.Info.Author, command.Info.Description);
            if (info == current) return null;
            if (mixedState is {} mixed)
            {
                var after = mixed.WithInfo(info);
                MixedWire.ValidateTransition(mixed, after);
                mixedState = after;
            }
            else
            {
                var state = terrainState!;
                SaveCodec.ValidateTerrainAdmission(new TerrainSessionState(state.World.WithInfo(info), state.Provenance, state.ConstructionMode,
                    state.Clock.Capture(), state.Paused, state.Random.Capture(), checked(state.Revision + 1)));
                state.SetInfo(info);
            }
            return null;
        }
        catch (Exception e) when (e is ArgumentException or OverflowException or InvalidDataException) { return Rejections.Code(e, "invalidInput"); }
    }
}
