namespace Stoa.Api.Domain;
using System.Text.Json.Serialization;
public sealed record Money 
{
    public decimal Amount { get; }
    public string Currency { get; }

    [JsonConstructor]
    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }
    public static Money Create(decimal amount, string currency)
    {
        if (amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be greater than 0.");
        }
        var normalizedCurrency = (currency??string.Empty).Trim().ToUpperInvariant();
        if (normalizedCurrency.Length != 3 || !normalizedCurrency.All(char.IsLetter))
        {
            throw new ArgumentException("Currency must be a 3-letter uppercase ISO currency code.", nameof(currency));
        }
        return new Money(amount, normalizedCurrency);
    }
}

