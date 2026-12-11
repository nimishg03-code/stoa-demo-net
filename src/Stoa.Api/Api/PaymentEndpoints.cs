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

}
