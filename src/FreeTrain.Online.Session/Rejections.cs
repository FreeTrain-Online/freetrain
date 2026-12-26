using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

// Maps a refused operation's exception to its rejection or preview reason. Money
// leaving the Int64 range (ECON-D033) always reports `moneyLimit`, whichever command
// or quote reached the ledger; anything else keeps the caller's specific code.
internal static class Rejections
{
    public const string MoneyLimit = "moneyLimit";
    // Hard bankruptcy: the world is over and takes no more commands.
    public const string GameOver = "gameOver";
    public static string Code(Exception error, string fallback) => error is MoneyLimitException ? MoneyLimit : fallback;
}
