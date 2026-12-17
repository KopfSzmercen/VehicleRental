namespace VehicleRental.Rentals.Domain;

internal sealed record Money
{
    public Money(int amount, Currency currency)
    {
        if (amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount cannot be negative.");

        Amount = amount;
        Currency = currency;
    }

    public int Amount { get; }
    public Currency Currency { get; }

    // C# requires < and > to be defined together; only < is used.
    public static bool operator >(Money left, Money right)
    {
        return CompareAmounts(left, right) > 0;
    }

    public static bool operator <(Money left, Money right)
    {
        return CompareAmounts(left, right) < 0;
    }

    private static int CompareAmounts(Money left, Money right)
    {
        if (left.Currency != right.Currency)
            throw new InvalidOperationException("Cannot compare money with different currencies.");

        return left.Amount.CompareTo(right.Amount);
    }
}