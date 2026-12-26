using System.Globalization;

namespace Wallet.Core;

public readonly record struct Money : IComparable<Money>
{
    public static readonly Money Zero = new(0);

    // Largest dollar amount whose cents still fit in a long.
    private const decimal MaxDollars = long.MaxValue / 100m;

    public long Cents { get; }

    private Money(long cents)
    {
        if (cents < 0) throw new ArgumentOutOfRangeException(nameof(cents), "Money cannot be negative.");
        Cents = cents;
    }

    public static Money FromCents(long cents) => new(cents);

    public static bool TryParse(string input, out Money result)
    {
        result = Zero;
        if (!decimal.TryParse(input, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
            return false;
        if (value <= 0m || value > MaxDollars)
            return false;
        if (decimal.Round(value, 2) != value)
            return false;

        var cents = decimal.ToInt64(value * 100m);
        result = new Money(cents);
        return true;
    }

    public static Money operator +(Money a, Money b) => new(checked(a.Cents + b.Cents));
    public static Money operator -(Money a, Money b) => new(checked(a.Cents - b.Cents));
    public static bool operator >=(Money a, Money b) => a.Cents >= b.Cents;
    public static bool operator <=(Money a, Money b) => a.Cents <= b.Cents;
    public static bool operator >(Money a, Money b) => a.Cents > b.Cents;
    public static bool operator <(Money a, Money b) => a.Cents < b.Cents;

    public int CompareTo(Money other) => Cents.CompareTo(other.Cents);

    // Multiply by a multiplier given as hundredths (e.g. 143 = 1.43x), half-up rounding.
    public Money MultiplyByHundredths(int hundredths)
    {
        if (hundredths < 0) throw new ArgumentOutOfRangeException(nameof(hundredths));
        var raw = checked(Cents * hundredths);
        var quotient = raw / 100L;
        var remainder = raw % 100L;
        return new Money(remainder >= 50L ? quotient + 1L : quotient);
    }

    public override string ToString() =>
        $"${Cents / 100L}.{Cents % 100L:D2}";
}
