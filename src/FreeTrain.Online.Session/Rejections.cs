using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

// Maps a refused operation's exception to its rejection or preview reason. Money
// leaving the Int64 range (ECON-D033) always reports `moneyLimit`, whichever command
// or quote reached the ledger. A world that would hold more objects than a save can
// reports `worldObjectLimit`; anything else keeps the caller's specific code.
internal static class Rejections
{
    public const string MoneyLimit = "moneyLimit";
    public const string WorldObjectLimit = "worldObjectLimit";
    // Hard bankruptcy: the world is over and takes no more commands.
    public const string GameOver = "gameOver";
    public static string Code(Exception error, string fallback) => error is MoneyLimitException ? MoneyLimit :
        MixedWire.IsObjectLimit(error) ? WorldObjectLimit : fallback;
}
