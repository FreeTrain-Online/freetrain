using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using FreeTrain.Online.Contracts;

namespace FreeTrain.Online.Persistence;

// Value equality of wire records for the publication differences, without
// serializing them. Record equality compares arrays by reference; this compares
// them element by element. It is never looser than the wire JSON: equal values
// encode identically, as doubles and floats compare by their bits (so 0 and -0
// differ) and any member type it does not know is compared by its JSON encoding.
// It may be stricter (an ignored member, a NaN payload), which only resends a row.
internal static class WireEquality
{
    private static readonly JsonSerializerOptions Json = WireJson.CreateOptions();

    public static bool Equal<T>(T left, T right) => Compiled<T>.Equal(left, right);

    private static class Compiled<T>
    {
        public static readonly Func<T, T, bool> Equal = Build();
        private static Func<T, T, bool> Build()
        {
            var left = Expression.Parameter(typeof(T)); var right = Expression.Parameter(typeof(T));
            return Expression.Lambda<Func<T, T, bool>>(Members(typeof(T), left, right), left, right).Compile();
        }
    }

    private static Expression Members(Type type, Expression left, Expression right)
    {
        if (type.IsArray && type.GetArrayRank() == 1)
            return Call(nameof(Arrays), type.GetElementType()!, left, right);
        if (!type.IsClass || !type.IsSealed || type == typeof(string)) return Value(type, left, right);
        var all = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0)
            .Select(p => Value(p.PropertyType, Expression.Property(left, p), Expression.Property(right, p)))
            .Aggregate((Expression)Expression.Constant(true), Expression.AndAlso);
        return Expression.OrElse(Expression.ReferenceEqual(left, right),
            Expression.AndAlso(Expression.AndAlso(Expression.ReferenceNotEqual(left, Expression.Constant(null)),
                Expression.ReferenceNotEqual(right, Expression.Constant(null))), all));
    }

    private static Expression Value(Type type, Expression left, Expression right)
    {
        if (type == typeof(double))
            return Expression.Equal(Expression.Call(typeof(BitConverter), nameof(BitConverter.DoubleToInt64Bits), null, left),
                Expression.Call(typeof(BitConverter), nameof(BitConverter.DoubleToInt64Bits), null, right));
        if (type == typeof(float))
            return Expression.Equal(Expression.Call(typeof(BitConverter), nameof(BitConverter.SingleToInt32Bits), null, left),
                Expression.Call(typeof(BitConverter), nameof(BitConverter.SingleToInt32Bits), null, right));
        if (type.IsEnum || type == typeof(string) || type == typeof(bool) || type == typeof(char) || type == typeof(Int128) ||
            type.IsPrimitive && type != typeof(IntPtr) && type != typeof(UIntPtr))
            return Call(nameof(Default), type, left, right);
        if (Nullable.GetUnderlyingType(type) is {} inner)
            return Expression.AndAlso(Expression.Equal(Expression.Property(left, "HasValue"), Expression.Property(right, "HasValue")),
                Expression.OrElse(Expression.Not(Expression.Property(left, "HasValue")),
                    Value(inner, Expression.Property(left, "Value"), Expression.Property(right, "Value"))));
        if (type.IsArray && type.GetArrayRank() == 1 || type.IsClass && type.IsSealed)
            return Call(nameof(Equal), type, left, right);
        return Call(nameof(Encoded), type, left, right);
    }

    private static MethodCallExpression Call(string name, Type type, Expression left, Expression right) =>
        Expression.Call(typeof(WireEquality).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)!
            .MakeGenericMethod(type), left, right);

    private static bool Default<T>(T left, T right) => EqualityComparer<T>.Default.Equals(left, right);
    private static bool Encoded<T>(T left, T right) =>
        JsonSerializer.Serialize(left, Json) == JsonSerializer.Serialize(right, Json);
    private static bool Arrays<T>(T[]? left, T[]? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left == null || right == null || left.Length != right.Length) return false;
        for (var i = 0; i < left.Length; i++) if (!Compiled<T>.Equal(left[i], right[i])) return false;
        return true;
    }
}
