using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Stoa.Api.Api;
using Stoa.Api.Infrastructure;

namespace Stoa.Tests;

public sealed class CqrsTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly HttpClient _client;
    
    public CqrsTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetById_AfterAuthorize_ReturnsProjectedStatus()
    {
        var created = await CreatePaymentAsync(120m, "USD");
        await _client.PostAsync($"/payments/{created.Id}/authorize", null);

        var response = await _client.GetAsync($"/payments/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var summary = await response.Content.ReadFromJsonAsync<PaymentSummary>(JsonOptions);
        Assert.Equal(created.Id, summary!.Id);
        Assert.Equal("Authorized", summary.Status);
    }
    [Fact]
    public async Task List_FilterByStatus_ReturnsOnlyMatchingPayments()
    {
        var created = await CreatePaymentAsync(80m, "EUR");
        await _client.PostAsync($"/payments/{created.Id}/authorize", null);
        await _client.PostAsync($"/payments/{created.Id}/capture", null);

        var response = await _client.GetAsync("/payments?status=captured");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = await response.Content.ReadFromJsonAsync<List<PaymentSummary>>(JsonOptions);
        Assert.Contains(items!, p => p.Id == created.Id && p.Status == "Captured");
    }

    [Fact]
    public async Task GetEvents_AfterTransitions_ReturnsOrderedAuditStream()
    {
        var created = await CreatePaymentAsync(50m, "GBP");
        await _client.PostAsync($"/payments/{created.Id}/authorize", null);

        var response = await _client.GetAsync($"/payments/{created.Id}/events");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = await response.Content.ReadFromJsonAsync<List<JsonElement>>(JsonOptions);
        Assert.Equal(2, events!.Count);
        Assert.Equal("PaymentCreated", events[0].GetProperty("eventType").GetString());
        Assert.Equal("PaymentAuthorized", events[1].GetProperty("eventType").GetString());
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