namespace Stoa.Api.Api;
using Stoa.Api.Domain;
// HTTP request and response contracts.
// TODO: Define CreatePaymentRequest (Amount, Currency) and PaymentResponse DTOs.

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