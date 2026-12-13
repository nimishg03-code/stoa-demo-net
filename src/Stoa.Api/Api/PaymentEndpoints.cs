namespace Stoa.Api.Api;
using Stoa.Api.Domain;
using Stoa.Api.Infrastructure;
// Minimal API endpoint mappings for payments.
// TODO: Map POST /payments (validate Idempotency-Key header, Amount > 0, return 201/200/400/422).
// TODO: Map POST /payments/{id}/{action} (parse action, apply state machine, return 200/400/404/409).
public static class PaymentEndpoints
{
    private static readonly IReadOnlyDictionary<string, PaymentAction> ActionMap = 
        new Dictionary<string, PaymentAction>(StringComparer.OrdinalIgnoreCase)
        {
            ["authorize"] = PaymentAction.Authorize,
            ["capture"] = PaymentAction.Capture,
            ["fail"] = PaymentAction.Fail,
        };
    public static void MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/payments", CreatePayment);
        app.MapPost("/payments/{id:guid}/{action}", TransitionPayment);
        app.MapPost("/payments/{id:guid}/settle", SettlePayment);
        app.MapGet("/payments", ListPayments);
        app.MapGet("/payments/{id:guid}", GetPaymentById);
        app.MapGet("/payments/{id:guid}/events", GetPaymentEvents);
    }
    private static IResult ListPayments(string? status, PaymentReadStore readStore) =>
        Results.Ok(readStore.List(status));
    private static IResult GetPaymentById(Guid id, PaymentReadStore readStore)
    {
        var payment = readStore.GetById(id);
        return payment is null ? Results.NotFound(new { error = "Payment not found."}) : Results.Ok(payment);
    }
    private static IResult GetPaymentEvents(Guid id, IEventStore eventStore)
    {
        var events = eventStore.LoadStream(id);
        return events.Count == 0
        ? Results.NotFound(new { error = "Payment not found."})
        : Results.Ok(events.Select((e, i) => new
        {
           version = i + 1,
           eventType = e.GetType().Name,
           occurredAt = e.OccurredAt,
           data = (object)e
        }));
    }

    private static IResult CreatePayment(CreatePaymentRequest request, HttpRequest httpRequest, IPaymentStore store)
    {
        if(!httpRequest.Headers.TryGetValue("Idempotency-Key", out var keyValues) || string.IsNullOrWhiteSpace(keyValues.FirstOrDefault()))
        {
            return Results.BadRequest(new { error = "Idempotency-Key header is required."});
        }

        var idempotencyKey = keyValues.First()!.Trim();
        try
        {
            _ = Money.Create(request.Amount, request.Currency);
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(new { error = ex.Message});
        }
        var result = store.CreateOrGet(idempotencyKey, request.Amount, request.Currency);

        return result.Status switch
        {
            CreatePaymentStatus.Created => Results.Created($"/payments/{result.Payment!.Id}",
            PaymentResponse.From(result.Payment)),
            CreatePaymentStatus.Replayed => Results.Ok(PaymentResponse.From(result.Payment!)),
            CreatePaymentStatus.KeyConflict => Results.UnprocessableEntity(new { error = "Idempotency-Key already used with different request."}),
            _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
    private static IResult TransitionPayment(Guid id, string action, IPaymentStore store)
    {
        if(!ActionMap.TryGetValue(action, out var parsedAction))
        {
            return Results.BadRequest(new { error = $"Unknown action '{action}'."});
        }
        var result = store.Transition(id, parsedAction);
        return result.Status switch
        {
            TransitionStatus.Succeeded => Results.Ok(PaymentResponse.From(result.Payment!)),
            TransitionStatus.NotFound => Results.NotFound(new { error = "Payment Not found."}),
            TransitionStatus.InvalidTransition => Results.Conflict(new { error = $"Cannot '{action}' payment in its current state."}),
            TransitionStatus.ConcurrencyConflict => Results.Conflict(new {error = "Payment was modified concurrently, Please retry."}),
            _ => Results.StatusCode(StatusCodes.Status500InternalServerError),
        };
    }
    private static IResult SettlePayment(Guid id, HttpRequest httpRequest, PaymentSettlementSaga saga)
    {
        var simulateFailure = httpRequest.Headers.TryGetValue("X-Simulate-Failure", out var flag) 
        && bool.TryParse(flag.FirstOrDefault(), out var parsed)
        && parsed;

        var result = saga.Settle(id, simulateFailure);
        return result.Status switch{
            SagaStatus.Completed => Results.Ok(PaymentResponse.From(result.Payment!)),
            SagaStatus.Compensated => Results.Json(new {error = "Banking rail failed: payment compensated to Fail."
            , payment = PaymentResponse.From(result.Payment!)}, statusCode: StatusCodes.Status422UnprocessableEntity),
            SagaStatus.NotFound => Results.NotFound(new { error = "Payment Not Found."}),
            SagaStatus.InvalidTransition => Results.Conflict(new {error = "Only Created payments can be settled."}),
            SagaStatus.ConcurrencyConflict => Results.Conflict(new { error = "Payment was modified concurrently. Please retry."}),
            _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

}
