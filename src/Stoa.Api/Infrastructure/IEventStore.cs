using Stoa.Api.Domain;

namespace Stoa.Api.Infrastructure;

public enum AppendResult
{
    Succeeded,
    ConcurrencyConflict
}

public interface IEventStore
{
    IReadOnlyList<PaymentEvent> LoadStream(Guid aggregateId);
    AppendResult Append(Guid aggregateId, int expectedVersion, IReadOnlyList<PaymentEvent> newEvents);
}