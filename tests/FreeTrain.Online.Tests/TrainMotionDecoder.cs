using FreeTrain.Online.Contracts;

namespace FreeTrain.Online.Tests;

// The browser's reading of a packed motion step (web/src/lib/train-motion-contract.ts).
internal static class TrainMotionDecoder
{
    internal sealed record Slope(int Climb, int Level);
    internal sealed record Pose(PositionRead Position, int Heading, int Outgoing, bool Reversed, Slope? Slope);
    internal sealed record Car(long CarId, Pose From, Pose To);
    private static readonly (int X, int Y)[] directions = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];

    public static Car[] Cars(TrainMotionStepRead step)
    {
        if (step.Path.Length != step.Cars.Length * 6 || step.Slopes is {} s && s.Length != step.Cars.Length * 2)
            throw new InvalidOperationException("Malformed motion step.");
        return step.Cars.Select((id, i) =>
        {
            if (step.Path.AsSpan(i * 6, 6) is not [var x, var y, var z, var heading, var outgoing, var next]) throw new InvalidOperationException();
            var from = Read(step.Slopes?[i * 2]); var to = Read(step.Slopes?[i * 2 + 1]);
            var rise = from is {} a ? (a.Level == 1 && heading == a.Climb ? 1 : a.Level == 2 && heading == (a.Climb + 4) % 8 ? -1 : 0) : 0;
            var (dx, dy) = directions[outgoing];
            return new Car(id, new(new(x, y, z), heading, outgoing, step.Reversed, from),
                new(new(x + dx, y + dy, z + rise), outgoing, next, step.Reversed, to));
        }).ToArray();
        static Slope? Read(int? packed) => packed is null or < 0 ? null : new(packed.Value / 4 * 2, packed.Value % 4);
    }
}
