namespace Stoa.Api.Domain;

public static class PaymentStateMachine
{
    private static readonly IReadOnlyDictionary<(PaymentState Current, PaymentAction Action), PaymentState> AllowedTransitions =
    new Dictionary<(PaymentState, PaymentAction), PaymentState>
    {
        [(PaymentState.Created, PaymentAction.Authorize)] = PaymentState.Authorized,
        [(PaymentState.Authorized, PaymentAction.Capture)] = PaymentState.Captured,
        [(PaymentState.Created, PaymentAction.Fail)] = PaymentState.Failed,
        [(PaymentState.Authorized, PaymentAction.Fail)] = PaymentState.Failed
    };
    public static bool TryTransition(PaymentState current, PaymentAction action, out PaymentState nextState) =>
        AllowedTransitions.TryGetValue((current, action), out nextState);
}