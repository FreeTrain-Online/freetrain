using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace FreeTrain.Online.Simulation;

public enum WeatherKind { Clear, Rain, Snow }

// Authoritative shared weather state (STRETCH-WEATHER).
// ChangedMinute is the absolute game minute of the latest transition (0 while in the
// initial Clear state so saves before weather first transitions omit the field).
public sealed record WeatherState(WeatherKind Kind, long ChangedMinute)
{
    public static WeatherState Clear { get; } = new(WeatherKind.Clear, 0);
    public bool IsDefault => Kind == WeatherKind.Clear && ChangedMinute == 0;
    public void Validate(long currentMinute)
    {
        if (!Enum.IsDefined(Kind) || ChangedMinute < 0 || ChangedMinute > GameTime.MaximumMinute || ChangedMinute > currentMinute)
            throw new ArgumentException("Invalid weather state.");
    }
}

// A-Train IV-inspired seasonal probabilistic weather model.
// Evaluated every six in-game hours (00:00, 06:00, 12:00, 18:00) using a deterministic
// hash of (worldSeed, absoluteMinute) so existing ExAV parity RandomStreams are never
// perturbed. Rain occurs in March–November and snow in December–February; monthly
// weights match A-Train IV's Japanese climate curve (peaking in June tsuyu and October).
public static class WeatherModel
{
    public const long EvaluationInterval = 6 * GameTime.Hour;
    public const long MaximumPrecipitationDuration = 72 * GameTime.Hour;
    private const uint StartDenominator = 242;
    private const uint StopDenominator = 50;

    // 1-based month index -> weight[month - 1]: Jan..Dec.
    private static readonly byte[] MonthlyWeights = [8, 12, 8, 5, 5, 20, 5, 5, 6, 10, 5, 5];

    public static int MonthlyWeight(int month) =>
        month is >= 1 and <= 12 ? MonthlyWeights[month - 1] : throw new ArgumentOutOfRangeException(nameof(month));

    public static WeatherKind SeasonalPrecipitation(int month) =>
        month is 12 or 1 or 2 ? WeatherKind.Snow : WeatherKind.Rain;

    public static bool IsDiscretionary(string populationKind) => populationKind is
        "LeisureLandPopulation" or "LeisureHotelPopulation" or "ShopperPopulation" or
        "RestaurantPopulation" or "BarPopulation";

    // ~10% dip for discretionary travel during rain or snow (truncating integer arithmetic).
    public static int ApplyDemandFactor(int raw, string populationKind, WeatherKind weather) =>
        weather == WeatherKind.Clear || !IsDiscretionary(populationKind) ? raw : checked(raw * 9) / 10;

    // ~10% attendance dip for outdoor stadium matches during rain or snow.
    public static int ApplyStadiumAttendanceFactor(int audience, WeatherKind weather) =>
        weather == WeatherKind.Clear ? audience : checked(audience * 9) / 10;

    public static WeatherState Advance(WeatherState current, GameTime time, int worldSeed)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (time.AbsoluteMinute % EvaluationInterval != 0) return current;
        var weight = (uint)MonthlyWeight(time.Month);
        var seasonal = SeasonalPrecipitation(time.Month);
        var roll = Roll(worldSeed, time.AbsoluteMinute);
        if (current.Kind == WeatherKind.Clear)
            return roll % StartDenominator < weight ? new(seasonal, time.AbsoluteMinute) : current;
        if (time.AbsoluteMinute - current.ChangedMinute >= MaximumPrecipitationDuration ||
            current.Kind != seasonal ||
            roll % StopDenominator < weight)
            return new(WeatherKind.Clear, time.AbsoluteMinute);
        return current;
    }

    private static uint Roll(int worldSeed, long absoluteMinute)
    {
        Span<byte> input = stackalloc byte[32];
        var prefix = "freetrain-weather-v1"u8; // 20 bytes
        prefix.CopyTo(input);
        BinaryPrimitives.WriteInt32LittleEndian(input[20..24], worldSeed);
        BinaryPrimitives.WriteInt64LittleEndian(input[24..32], absoluteMinute);
        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(input, digest);
        return BinaryPrimitives.ReadUInt32LittleEndian(digest);
    }

    public static string ToWire(WeatherKind kind) => kind switch
    {
        WeatherKind.Clear => "clear",
        WeatherKind.Rain => "rain",
        WeatherKind.Snow => "snow",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static WeatherKind FromWire(string kind) => kind switch
    {
        "clear" => WeatherKind.Clear,
        "rain" => WeatherKind.Rain,
        "snow" => WeatherKind.Snow,
        _ => throw new ArgumentException("Unknown weather kind.", nameof(kind))
    };
}
