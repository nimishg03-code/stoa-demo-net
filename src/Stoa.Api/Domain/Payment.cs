namespace Stoa.Api.Domain;

// Core payment entity.
// TODO: Define sealed record Payment with Id, Amount (decimal), Currency, State, CreatedAt, UpdatedAt.
// TODO: Add Payment.Create(amount, currency) and WithState(nextState).
/*public sealed record Payment(
    Guid Id,
    decimal Amount,
    string Currency,
    PaymentState State,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static Payment Create(decimal amount, string currency)
    {
        var now = DateTimeOffset.UtcNow;
        return new Payment(
            Guid.NewGuid(),
            amount,
            currency.Trim().ToUpperInvariant(),
            PaymentState.Created,
            now,
            now);
    }
    public Payment WithState(PaymentState nextState)
    {
        return this with { State = nextState, UpdatedAt = DateTimeOffset.UtcNow };
    }
}*/
public sealed class Payment
{
    public Guid Id { get; private set; }
    public Money Amount{ get; private set ;} = null!;
    public PaymentState State { get; private set; }
    public int Version { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private Payment() {}

    public static Payment Rehydrate(IEnumerable<PaymentEvent> events)
    {
        var payment = new Payment();
        foreach (var @event in events)
        {
            payment.Apply(@event);
        }
        return payment;
    }
    private void Apply(PaymentEvent @event)
    {
        switch(@event)
        {
            case PaymentCreated e:
                Id = e.AggregateId;
                Amount = e.Amount;
                State = PaymentState.Created;
                CreatedAt = e.OccurredAt;
                UpdatedAt = e.OccurredAt;
                break;
            case PaymentAuthorized e:
                State = PaymentState.Authorized;
                UpdatedAt = e.OccurredAt;
                break;
            case PaymentCaptured e:
                State = PaymentState.Captured;
                UpdatedAt = e.OccurredAt;
                break;
            case PaymentFailed e:
                State = PaymentState.Failed;
                UpdatedAt = e.OccurredAt;
                break;
        }
        Version++;
    }
    public static PaymentCreated Create(Guid id, Money amount, DateTimeOffset now) => new(id, amount, now);
    public bool TryDecide(PaymentAction action, DateTimeOffset now, out PaymentEvent? newEvent)
    {
        if(!PaymentStateMachine.TryTransition(State, action, out _))
        {
            newEvent = null;
            return false;
        }
        newEvent = action switch
        {
            PaymentAction.Authorize => new PaymentAuthorized(Id, now),
            PaymentAction.Capture => new PaymentCaptured(Id, now),
            PaymentAction.Fail => new PaymentFailed(Id, now),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unsupported action.")
        };
        return true;
    }
}