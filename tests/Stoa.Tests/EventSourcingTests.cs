using Stoa.Api.Domain;
using Stoa.Api.Infrastructure;

namespace Stoa.Tests;

// Tests for Money value object, Payment aggregate Decide/Apply/Rehydrate, and SqliteEventStore concurrency.
public sealed class EventSourcingTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"stoa-es-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }

    // Money value object tests
    [Fact]
    public void Money_Create_NormalizesCurrencyAndSupportsValueEquality()
    {
        var a = Money.Create(100.50m, " usd ");
        var b = Money.Create(100.50m, "USD");

        Assert.Equal("USD", a.Currency);
        Assert.Equal(a, b);
    }

    [Theory]
    [InlineData(0, "USD")]
    [InlineData(-5, "USD")]
    [InlineData(10, "")]
    [InlineData(10, "US")]
    [InlineData(10, "123")]
    [InlineData(10, "USDX")]
    public void Money_Create_InvalidInputs_ThrowArgumentException(decimal amount, string currency)
    {
        Assert.ThrowsAny<ArgumentException>(() => Money.Create(amount, currency));
    }

    // Payment aggregate Decide/Apply/Rehydrate tests
    [Fact]
    public void Payment_Rehydrate_FoldsEventsAndTracksVersion()
    {
        var id = Guid.NewGuid();
        var t0 = DateTimeOffset.UtcNow;
        var events = new PaymentEvent[]
        {
            Payment.Create(id, Money.Create(50m, "EUR"), t0),
            new PaymentAuthorized(id, t0.AddSeconds(1)),
            new PaymentCaptured(id, t0.AddSeconds(2))
        };

        var payment = Payment.Rehydrate(events);

        Assert.Equal(id, payment.Id);
        Assert.Equal(Money.Create(50m, "EUR"), payment.Amount);
        Assert.Equal(PaymentState.Captured, payment.State);
        Assert.Equal(3, payment.Version);
    }

    [Fact]
    public void Payment_TryDecide_ValidAction_ProducesEventWithoutMutatingState()
    {
        var id = Guid.NewGuid();
        var t0 = DateTimeOffset.UtcNow;
        var payment = Payment.Rehydrate([Payment.Create(id, Money.Create(25m, "USD"), t0)]);

        var ok = payment.TryDecide(PaymentAction.Authorize, t0.AddSeconds(1), out var newEvent);

        Assert.True(ok);
        Assert.IsType<PaymentAuthorized>(newEvent);
        Assert.Equal(PaymentState.Created, payment.State);
        Assert.Equal(1, payment.Version);
    }

    [Fact]
    public void Payment_TryDecide_IllegalAction_ReturnsFalseAndNoEvent()
    {
        var id = Guid.NewGuid();
        var payment = Payment.Rehydrate([Payment.Create(id, Money.Create(25m, "USD"), DateTimeOffset.UtcNow)]);

        var ok = payment.TryDecide(PaymentAction.Capture, DateTimeOffset.UtcNow, out var newEvent);

        Assert.False(ok);
        Assert.Null(newEvent);
    }

    // SqliteEventStore optimistic concurrency tests
    [Fact]
    public void SqliteEventStore_AppendWithStaleExpectedVersion_ReturnsConcurrencyConflict()
    {
        var store = new SqliteEventStore($"Data Source={_dbPath}");
        var id = Guid.NewGuid();
        var t0 = DateTimeOffset.UtcNow;

        var first = store.Append(id, expectedVersion: 0, [Payment.Create(id, Money.Create(10m, "USD"), t0)]);
        Assert.Equal(AppendResult.Succeeded, first);

        // Two writers both think the stream is at version 1
        var writerA = store.Append(id, expectedVersion: 1, [new PaymentAuthorized(id, t0.AddSeconds(1))]);
        var writerB = store.Append(id, expectedVersion: 1, [new PaymentFailed(id, t0.AddSeconds(2))]);

        Assert.Equal(AppendResult.Succeeded, writerA);
        Assert.Equal(AppendResult.ConcurrencyConflict, writerB);

        var stream = store.LoadStream(id);
        Assert.Equal(2, stream.Count);
        Assert.IsType<PaymentCreated>(stream[0]);
        Assert.IsType<PaymentAuthorized>(stream[1]);
    }
}
