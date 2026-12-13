using System.Data;
using System.Globalization;
using Stoa.Api.Domain;

namespace Stoa.Api.Infrastructure;

public sealed class EventSourcedPaymentStore : IPaymentStore
{
    private readonly SqliteEventStore _eventStore;
    public EventSourcedPaymentStore(SqliteEventStore eventStore)
    {
        _eventStore = eventStore;
        using var connection = _eventStore.OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS idempotency_keys (
                KEY TEXT PRIMARY KEY,
                amount TEXT NOT NULL,
                currency TEXT NOT NULL,
                payment_id TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
        """;
        cmd.ExecuteNonQuery();
    }
    public CreatePaymentResult CreateOrGet(string idempotencyKey, decimal amount, string currency)
    {
        var money = Money.Create(amount, currency);
        using var connection = _eventStore.OpenConnection();
        using var tx = connection.BeginTransaction(IsolationLevel.Serializable);

        using (var checkCmd = connection.CreateCommand())
        {
            checkCmd.Transaction = tx;
            checkCmd.CommandText = "SELECT amount, currency, payment_id FROM idempotency_keys WHERE key = @key;";
            checkCmd.Parameters.AddWithValue("@key", idempotencyKey);

            using var reader = checkCmd.ExecuteReader();
            if(reader.Read())
            {
                var existingMoney = Money.Create(
                    decimal.Parse(reader.GetString(0), CultureInfo.InvariantCulture), reader.GetString(1));
                var paymentId = Guid.Parse(reader.GetString(2));

                if(existingMoney == money)
                {
                    var history = SqliteEventStore.LoadStream(connection, paymentId, tx);
                    return new CreatePaymentResult(CreatePaymentStatus.Replayed, Payment.Rehydrate(history));
                }
                return new CreatePaymentResult(CreatePaymentStatus.KeyConflict, null);
            }
        }
        var now = DateTimeOffset.UtcNow;
        var createdEvent = Payment.Create(Guid.NewGuid(), money , now);
        var appendResult = SqliteEventStore.Append(
            connection,
            tx,
            createdEvent.AggregateId,
            expectedVersion: 0,
            [createdEvent]
        );
        if (appendResult == AppendResult.ConcurrencyConflict) 
        {
            return new CreatePaymentResult(CreatePaymentStatus.KeyConflict, null);
        }
        using (var insertKey = connection.CreateCommand())
        {
            insertKey.Transaction = tx;
            insertKey.CommandText = """
                INSERT INTO idempotency_keys (key, amount, currency, payment_id, created_at)
                VALUES (@key, @amount, @currency, @payment_id, @created_at);
            """;
            insertKey.Parameters.AddWithValue("@key", idempotencyKey);
            insertKey.Parameters.AddWithValue("@amount", money.Amount.ToString(CultureInfo.InvariantCulture));
            insertKey.Parameters.AddWithValue("@currency", money.Currency);
            insertKey.Parameters.AddWithValue("@payment_id", createdEvent.AggregateId.ToString());
            insertKey.Parameters.AddWithValue("@created_at", now.ToString("O"));
            insertKey.ExecuteNonQuery();
        }
        var created = Payment.Rehydrate([createdEvent]);
        PaymentReadStore.Project(connection, tx, created);
        tx.Commit();
        return new CreatePaymentResult(CreatePaymentStatus.Created, created);
    }
    public TransitionResult Transition(Guid id, PaymentAction action)
    {
        const int maxAttmempts = 3;
        for (var attempt = 0; attempt < maxAttmempts; attempt++)
        {
            using var connection = _eventStore.OpenConnection();
            using var tx = connection.BeginTransaction(IsolationLevel.Serializable);

            var history = SqliteEventStore.LoadStream(connection, id, tx);
            if(history.Count == 0) return new TransitionResult(TransitionStatus.NotFound, null);
            var payment = Payment.Rehydrate(history);
            if(!payment.TryDecide(action, DateTimeOffset.UtcNow, out var newEvent))
            {
                return new TransitionResult(TransitionStatus.InvalidTransition, null);
            }
            var appendResult = SqliteEventStore.Append(connection, tx, id, payment.Version, [newEvent!]);
            if(appendResult == AppendResult.Succeeded)
            {
                var updated = Payment.Rehydrate([.. history, newEvent!]);
                PaymentReadStore.Project(connection, tx, updated);
                tx.Commit();
                return new TransitionResult(TransitionStatus.Succeeded, updated);
            }   
        }
        return new TransitionResult(TransitionStatus.ConcurrencyConflict, null);
    }
}