using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

public sealed partial class SessionHost
{
    // P8-08 ConfigDialog 破産 tab OK (ECON-D006). The increment is a shared world rule,
    // so only the Owner applies it, like development settings and saves; Operators and
    // Observers are refused. Exactly the three offered values are admitted. The
    // change reschedules nothing and affects later bookings only. The show-message
    // flag is a per-client preference and never reaches the server.
    // HardBankruptcy (owner request, 26 December 2026) is part of the same rule: true ends
    // the game when funds run out. It cannot be chosen at zero funds, where it would end
    // the game at once.
    private string? ConfigureBankruptcy(ParticipantContext participant, ConfigureBankruptcyCommand command)
    {
        if (participant.Role != ParticipantRole.Owner) return "notAuthorized";
        if (!EconomicSettings.IsOffered(command.Increment) || command.ExpectedIncrement <= 0) return "invalidInput";
        try
        {
            var state = mixedState;
            // A terrain world has the default accounts; changing them makes it a
            // railway world, as the development settings and colour test do.
            if (state == null && terrainState is {} terrain)
                state = RailwayState(WorldEpoch, terrain.World.Revision, TerrainProfile.ContentVersion);
            if (state == null) return "operationUnavailable";
            if (state.Construction.Accounts.Settings.BankruptcyIncrement != command.ExpectedIncrement) return "staleRevision";
            var hard = command.HardBankruptcy ?? state.Construction.Accounts.Settings.Hard;
            if (hard && state.Construction.Accounts.Cash == 0) return "operationUnavailable";
            var after = state.WithEconomicSettings(state.Revision, new(command.Increment, hard));
            if (ReferenceEquals(after, state)) return null;
            MixedWire.ValidateTransition(state, after);
            mixedState = after; terrainState = null;
            return null;
        }
        catch (InvalidOperationException e) when (e.Message is "staleEpoch" or "staleRevision" or "operationUnavailable") { return e.Message; }
        catch (Exception e) when (e is ArgumentException or OverflowException or InvalidDataException or InvalidOperationException) { return Rejections.Code(e, "invalidInput"); }
    }
}
