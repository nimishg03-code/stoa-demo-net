using System.Globalization;
using Microsoft.Data.Sqlite;
using Stoa.Api.Domain;

namespace Stoa.Api.Infrastructure;

public sealed record PaymentSummary(
    Guid Id,
    decimal Amount,
    string Currency,
    string Status,
    DateTimeOffset UpdatedAt
);

//CQRS Read-Side -> Maintains and Queries the denormalized payment_read_model table
public sealed class PaymentReadStore
{
    private readonly SqliteEventStore _eventStore;
    public PaymentReadStore(SqliteEventStore eventStore)
    {
        _eventStore = eventStore;

        using var connection = _eventStore.OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS payment_read_model (
                payment_id TEXT PRIMARY KEY,
                amount TEXT NOT NULL,
                currency TEXT NOT NULL,
                status TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
        """;
        cmd.ExecuteNonQuery();
    }
    // Projection: Upsert the latest state whenever a write comit happens
    internal static void Project(SqliteConnection connection, SqliteTransaction tx, Payment payment)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO payment_read_model(payment_id, amount, currency, status, updated_at)
            VALUES(@id, @amount, @currency, @status, @updatedAt)
            ON CONFLICT(payment_id) DO UPDATE SET
            status = excluded.status,
            updated_at = excluded.updated_at;
        """;
        cmd.Parameters.AddWithValue("@id", payment.Id.ToString());
        cmd.Parameters.AddWithValue("@amount", payment.Amount.Amount.ToString(CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("@currency", payment.Amount.Currency);
        cmd.Parameters.AddWithValue("@status", payment.State.ToString());
        cmd.Parameters.AddWithValue("@updatedAt", payment.UpdatedAt.ToString("O"));
        cmd.ExecuteNonQuery();
    }
    
    public PaymentSummary? GetById(Guid id)
    {
        using var connection = _eventStore.OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT payment_id, amount, currency, status, updated_at FROM payment_read_model WHERE payment_id = @id";
        cmd.Parameters.AddWithValue("@id", id.ToString());

        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadRow(reader) : null;
    }
    
    public IReadOnlyList<PaymentSummary> List(string? status = null)
    {
        using var connection = _eventStore.OpenConnection();
        using var cmd = connection.CreateCommand();

        if(string.IsNullOrWhiteSpace(status))
        {
            cmd.CommandText = "SELECT payment_id, amount, currency, status, updated_at FROM payment_read_model ORDER BY updated_at DESC;";
        }
        else
        {
            cmd.CommandText = "SELECT payment_id, amount, currency, status, updated_at FROM payment_read_model WHERE status = @status COLLATE NOCASE ORDER BY updated_at DESC;";
            cmd.Parameters.AddWithValue("@status", status.Trim());
        }
        var items = new List<PaymentSummary>();
        using var reader = cmd.ExecuteReader();
        while(reader.Read())
        {
            items.Add(ReadRow(reader));
        }
        return items;
    }
    private static PaymentSummary ReadRow(SqliteDataReader reader) =>
        new(
            Guid.Parse(reader.GetString(0)),
            decimal.Parse(reader.GetString(1), CultureInfo.InvariantCulture),
            reader.GetString(2),
            reader.GetString(3),
            DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture)
        );
}