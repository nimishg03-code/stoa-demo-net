namespace Stoa.Api.Api;
using Stoa.Api.Domain;

public sealed record CreatePaymentRequest(decimal Amount, string Currency);

public sealed record PaymentResponse(
    Guid Id,
    decimal Amount,
    string Currency,
    PaymentState State,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static PaymentResponse From(Payment payment) => 
        new(
            payment.Id,
            payment.Amount.Amount,
            payment.Amount.Currency,
            payment.State,
            payment.CreatedAt,
            payment.UpdatedAt);
}