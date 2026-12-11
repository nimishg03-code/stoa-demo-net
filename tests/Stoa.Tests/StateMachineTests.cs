using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Stoa.Api.Api;
using Stoa.Api.Domain;

namespace Stoa.Tests;

// Tests for payment state machine rules (domain unit tests + HTTP endpoint integration tests).
public sealed class StateMachineTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _client;

    public StateMachineTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    // Domain transition table tests
    [Theory]
    [InlineData(PaymentState.Created, PaymentAction.Authorize, PaymentState.Authorized)]
    [InlineData(PaymentState.Created, PaymentAction.Fail, PaymentState.Failed)]
    [InlineData(PaymentState.Authorized, PaymentAction.Capture, PaymentState.Captured)]
    [InlineData(PaymentState.Authorized, PaymentAction.Fail, PaymentState.Failed)]
    public void TryTransition_ValidTransitions_ReturnExpectedNextState(
        PaymentState current,
        PaymentAction action,
        PaymentState expectedNext)
    {
        var allowed = PaymentStateMachine.TryTransition(current, action, out var nextState);

        Assert.True(allowed);
        Assert.Equal(expectedNext, nextState);
    }

    [Theory]
    [InlineData(PaymentState.Created, PaymentAction.Capture)]
    [InlineData(PaymentState.Authorized, PaymentAction.Authorize)]
    [InlineData(PaymentState.Captured, PaymentAction.Authorize)]
    [InlineData(PaymentState.Captured, PaymentAction.Capture)]
    [InlineData(PaymentState.Captured, PaymentAction.Fail)]
    [InlineData(PaymentState.Failed, PaymentAction.Authorize)]
    [InlineData(PaymentState.Failed, PaymentAction.Capture)]
    [InlineData(PaymentState.Failed, PaymentAction.Fail)]
    public void TryTransition_IllegalTransitions_ReturnFalse(PaymentState current, PaymentAction action)
    {
        var allowed = PaymentStateMachine.TryTransition(current, action, out _);

        Assert.False(allowed);
    }

    // HTTP endpoint transition tests
    [Fact]
    public async Task PostAction_AuthorizeThenCapture_TransitionsToCaptured()
    {
        var payment = await CreatePaymentAsync(100m, "USD");

        var authResponse = await _client.PostAsync($"/payments/{payment.Id}/authorize", null);
        Assert.Equal(HttpStatusCode.OK, authResponse.StatusCode);
        var authorized = await authResponse.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions);
        Assert.Equal(PaymentState.Authorized, authorized!.State);

        var captureResponse = await _client.PostAsync($"/payments/{payment.Id}/capture", null);
        Assert.Equal(HttpStatusCode.OK, captureResponse.StatusCode);
        var captured = await captureResponse.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions);
        Assert.Equal(PaymentState.Captured, captured!.State);
    }

    [Fact]
    public async Task PostAction_CaptureBeforeAuthorize_Returns409Conflict()
    {
        var payment = await CreatePaymentAsync(50m, "USD");

        var response = await _client.PostAsync($"/payments/{payment.Id}/capture", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task PostAction_AfterTerminalState_Returns409Conflict()
    {
        var payment = await CreatePaymentAsync(50m, "USD");

        var failResponse = await _client.PostAsync($"/payments/{payment.Id}/fail", null);
        Assert.Equal(HttpStatusCode.OK, failResponse.StatusCode);

        var retryAuth = await _client.PostAsync($"/payments/{payment.Id}/authorize", null);
        Assert.Equal(HttpStatusCode.Conflict, retryAuth.StatusCode);
    }

    [Fact]
    public async Task PostAction_UnknownPayment_Returns404NotFound()
    {
        var response = await _client.PostAsync($"/payments/{Guid.NewGuid()}/authorize", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PostAction_UnknownAction_Returns400BadRequest()
    {
        var payment = await CreatePaymentAsync(25m, "USD");

        var response = await _client.PostAsync($"/payments/{payment.Id}/refund", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<PaymentResponse> CreatePaymentAsync(decimal amount, string currency)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new CreatePaymentRequest(amount, currency))
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions))!;
    }
}
