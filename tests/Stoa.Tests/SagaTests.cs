using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Stoa.Api.Api;
using Stoa.Api.Domain;

namespace Stoa.Tests;

public sealed class SagaTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly HttpClient _client;

    public SagaTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Settle_HappyPath_AuthorizesThenCaptures()
    {
        var created = await CreatePaymentAsync(100m, "USD");
        var settleResponse = await _client.PostAsync($"/payments/{created.Id}/settle", null);
        Assert.Equal(HttpStatusCode.OK, settleResponse.StatusCode);
        var settled = await settleResponse.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions);
        Assert.Equal(PaymentState.Captured, settled!.State);
        
        var events = await _client.GetFromJsonAsync<List<JsonElement>>($"/payments/{created.Id}/events", JsonOptions);
        Assert.Equal(["PaymentCreated", "PaymentAuthorized", "PaymentCaptured"],
        events!.Select(e => e.GetProperty("eventType").GetString()!));
    }
    [Fact]
    public async Task Settle_BankFailure_CompensatesToFailed()
    {
        var created = await CreatePaymentAsync(100m, "USD");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/payments/{created.Id}/settle");
        request.Headers.Add("X-Simulate-Failure", "true");

        var settleResponse = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, settleResponse.StatusCode);

        var events = await _client.GetFromJsonAsync<List<JsonElement>>($"/payments/{created.Id}/events", JsonOptions);
        Assert.Equal(["PaymentCreated", "PaymentAuthorized", "PaymentFailed"],
            events!.Select(e => e.GetProperty("eventType").GetString()!));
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