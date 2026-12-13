namespace Stoa.Api.Domain;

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