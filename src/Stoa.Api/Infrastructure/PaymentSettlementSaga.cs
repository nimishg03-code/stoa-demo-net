using Stoa.Api.Domain;

namespace Stoa.Api.Infrastructure;

public enum SagaStatus 
{
    Completed,
    Compensated,
    NotFound,
    InvalidTransition,
    ConcurrencyConflict
}

public sealed record SagaResult(SagaStatus Status, Payment? Payment);

// Co-ordinating a 2 step settlement across the local store and third party banking rail, with compensation

public sealed class PaymentSettlementSaga(IPaymentStore store, IBankingRailClient bankingRail)
{
    public SagaResult Settle(Guid paymentId, bool simulateFailure)
    {
        //Step 1 - Reserve funds internally (Created -> Authorized)
        var auth = store.Transition(paymentId, PaymentAction.Authorize);
        if(auth.Status != TransitionStatus.Succeeded)
        {
            return auth.Status switch
            {
                TransitionStatus.NotFound => new(SagaStatus.NotFound, null),
                TransitionStatus.InvalidTransition => new(SagaStatus.InvalidTransition, null),
                _ => new(SagaStatus.ConcurrencyConflict, null)
            };
        }
        
        //Step 2 - Call external banking rail outside any DB transaction
        var bankSucceeded = bankingRail.Settle(auth.Payment!, simulateFailure);
        if(bankSucceeded)
        {
            var captured = store.Transition(paymentId, PaymentAction.Capture);
            return captured.Status == TransitionStatus.Succeeded
            ? new(SagaStatus.Completed, captured.Payment)
            : new(SagaStatus.ConcurrencyConflict, null);
        }
        //Compensation: Bank Failed, so revert the authorization (Authorized -> Failed).
            var failed = store.Transition(paymentId, PaymentAction.Fail);
            return failed.Status == TransitionStatus.Succeeded
            ? new(SagaStatus.Compensated, failed.Payment)
            : new(SagaStatus.ConcurrencyConflict, null);
    }
}