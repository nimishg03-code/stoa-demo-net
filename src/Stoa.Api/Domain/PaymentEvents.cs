namespace Stoa.Api.Domain;
public abstract record PaymentEvent(Guid AggregateId, DateTimeOffset OccurredAt);
public sealed record PaymentCreated(Guid AggregateId, Money Amount, DateTimeOffset OccurredAt)
    : PaymentEvent(AggregateId, OccurredAt);
public sealed record PaymentAuthorized(Guid AggregateId, DateTimeOffset OccurredAt) : PaymentEvent(AggregateId, OccurredAt);
public sealed record PaymentCaptured(Guid AggregateId, DateTimeOffset OccurredAt) : PaymentEvent(AggregateId, OccurredAt);
public sealed record PaymentFailed(Guid AggregateId, DateTimeOffset OccurredAt) : PaymentEvent(AggregateId, OccurredAt);

