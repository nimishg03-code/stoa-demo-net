using System.Data;
using Microsoft.Data.Sqlite;
using Stoa.Api.Domain;

namespace Stoa.Api.Infrastructure;

public sealed class SqliteEventStore : IEventStore
{
    private const int SqliteConstraintError = 19;
    private readonly string _connectionString;

    public SqliteEventStore(string connectionString)
    {
        _connectionString = connectionString;

        using var connection = OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS payment_events (
            aggregate_id TEXT NOT NULL,
            version INTEGER NOT NULL,
            event_type TEXT NOT NULL,
            payload TEXT NOT NULL,
            occurred_at TEXT NOT NULL,
            PRIMARY KEY (aggregate_id, version)
            );
        """;
        cmd.ExecuteNonQuery();
    }
    public IReadOnlyList<PaymentEvent> LoadStream(Guid aggregateId)
    {
        using var connection = OpenConnection();
        return LoadStream(connection, aggregateId, tx: null);
    }
    public AppendResult Append(Guid aggregateId, int expectedVersion, IReadOnlyList<PaymentEvent> newEvents)
    {
        using var connection = OpenConnection();
        using var tx = connection.BeginTransaction(IsolationLevel.Serializable);
        var result = Append(connection, tx, aggregateId, expectedVersion, newEvents);
        if(result == AppendResult.Succeeded)
        {
            tx.Commit();
        }
        return result;
    }
    internal static IReadOnlyList<PaymentEvent> LoadStream(SqliteConnection connection, Guid aggregateId, SqliteTransaction? tx)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT event_type, payload
            FROM payment_events
            WHERE aggregate_id = @id
            ORDER BY version ASC
            """;
        cmd.Parameters.AddWithValue("@id", aggregateId.ToString());

        var events = new List<PaymentEvent>();
        using var reader = cmd.ExecuteReader();
        while(reader.Read())
        {
            events.Add(PaymentEventSerializer.Deserialize(reader.GetString(0), reader.GetString(1)));
        }
        return events;
    }

    internal static AppendResult Append(
        SqliteConnection connection,
        SqliteTransaction tx,
        Guid aggregateId,
        int expectedVersion,
        IReadOnlyList<PaymentEvent> newEvents)
    {
        var nextVersion = expectedVersion;
        try
        {
            foreach (var @event in newEvents)
            {
                nextVersion++;
                var (eventType, payload) = PaymentEventSerializer.Serialize(@event);

                using var cmd = connection.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO payment_events (aggregate_id, version, event_type, payload, occurred_at)
                    VALUES (@aggregateId, @version, @eventType, @payload, @occurredAt)
                """;
                cmd.Parameters.AddWithValue("@aggregateId", aggregateId.ToString());
                cmd.Parameters.AddWithValue("@version", nextVersion);
                cmd.Parameters.AddWithValue("@eventType", eventType);
                cmd.Parameters.AddWithValue("@payload", payload);
                cmd.Parameters.AddWithValue("@occurredAt", @event.OccurredAt.ToString("O"));
                cmd.ExecuteNonQuery();
            }
            return AppendResult.Succeeded;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintError)
        {
            return AppendResult.ConcurrencyConflict;
        }
    }
    internal SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode = WAL; PRAGMA busy_timeout = 5000;";
        pragma.ExecuteNonQuery();
        return connection;
    }
}