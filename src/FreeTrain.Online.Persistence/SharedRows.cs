using System.Runtime.CompilerServices;

namespace FreeTrain.Online.Persistence;

// Live publications reuse the wire value of every unchanged immutable domain row,
// so LiveMixedDifference and StateDifference recognize it by reference instead of
// comparing a fresh copy. Keys are held weakly. Shared values reach only the live
// publication, whose readers never mutate it; saves and public reads keep owning
// fresh projections (share: false).
internal sealed class SharedRows<TDomain, TRead>(Func<TDomain, TRead> read) where TDomain : class where TRead : class
{
    private readonly ConditionalWeakTable<TDomain, TRead> rows = new();
    private readonly ConditionalWeakTable<TDomain, TRead>.CreateValueCallback create = row => read(row);
    public TRead Read(TDomain row, bool share) => share ? rows.GetValue(row, create) : read(row);
}
