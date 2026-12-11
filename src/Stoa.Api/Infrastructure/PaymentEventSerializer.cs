using System.Text.Json;
using Stoa.Api.Domain;

namespace Stoa.Api.Infrastructure;

public static class PaymentEventSerializer 
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly IReadOnlyDictionary<string, Type> EventTypes = new Dictionary<string, Type>
    {
        [nameof(PaymentCreated)] = typeof(PaymentCreated),
        [nameof(PaymentAuthorized)] = typeof(PaymentAuthorized),
        [nameof(PaymentCaptured)] = typeof(PaymentCaptured),
        [nameof(PaymentFailed)] = typeof(PaymentFailed),
    };
    public static (string EventType, string Payload) Serialize(PaymentEvent @event)
    {
        var type = @event.GetType();
        return (type.Name, JsonSerializer.Serialize(@event, type, JsonOptions));
    }
    public static PaymentEvent Deserialize(string eventType, string payload)
    {
        if(!EventTypes.TryGetValue(eventType, out var type))
        {
            throw new InvalidOperationException($"Unknown event type '{eventType}'.");
        }
        return (PaymentEvent)(JsonSerializer.Deserialize(payload, type, JsonOptions)
        ?? throw new InvalidOperationException($"Failed to deserialize {eventType}."));
    }
}