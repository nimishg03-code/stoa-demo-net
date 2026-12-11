namespace Stoa.Api.Infrastructure;
using Stoa.Api.Domain;
public enum CreatePaymentStatus{
    Created,
    Replayed,
    KeyConflict
};
public sealed record CreatePaymentResult(CreatePaymentStatus Status, Payment? Payment);
public enum TransitionStatus{
    Succeeded,
    NotFound,
    InvalidTransition,
    ConcurrencyConflict
};
public sealed record TransitionResult(TransitionStatus Status, Payment? Payment);

public interface IPaymentStore
{
    CreatePaymentResult CreateOrGet(string idempotencyKey, decimal amount, string currency);
    TransitionResult Transition(Guid id, PaymentAction action);
}