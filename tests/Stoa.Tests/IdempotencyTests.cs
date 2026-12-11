using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Stoa.Api.Api;
using Stoa.Api.Domain;

namespace Stoa.Tests;

// Tests for POST /payments validation, idempotency replay, body mismatch, and concurrency.
public sealed class IdempotencyTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _client;

    public IdempotencyTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task CreatePayment_MissingIdempotencyKey_Returns400BadRequest()
    {
        var response = await _client.PostAsJsonAsync("/payments", new CreatePaymentRequest(100m, "USD"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10.50)]
    public async Task CreatePayment_NonPositiveAmount_Returns400BadRequest(decimal amount)
    {
        var response = await PostPaymentAsync(Guid.NewGuid().ToString(), amount, "USD");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreatePayment_SameKeySameBody_Returns200WithOriginalPayment()
    {
        var key = Guid.NewGuid().ToString();

        var firstResponse = await PostPaymentAsync(key, 42.50m, "USD");
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        var first = await firstResponse.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions);

        // Replay with normalized-equivalent currency
        var secondResponse = await PostPaymentAsync(key, 42.50m, " usd ");
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        var second = await secondResponse.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions);

        Assert.Equal(first!.Id, second!.Id);
        Assert.Equal(PaymentState.Created, second.State);
    }

    [Fact]
    public async Task CreatePayment_SameKeyDifferentBody_Returns422UnprocessableEntity()
    {
        var key = Guid.NewGuid().ToString();

        var firstResponse = await PostPaymentAsync(key, 100m, "USD");
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);

        var differentAmount = await PostPaymentAsync(key, 200m, "USD");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, differentAmount.StatusCode);

        var differentCurrency = await PostPaymentAsync(key, 100m, "EUR");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, differentCurrency.StatusCode);
    }

    [Fact]
    public async Task CreatePayment_ConcurrentSameKey_CreatesOnlyOnce()
    {
        var key = Guid.NewGuid().ToString();

        var tasks = Enumerable.Range(0, 20)
            .Select(_ => PostPaymentAsync(key, 75m, "USD"))
            .ToArray();

        var responses = await Task.WhenAll(tasks);

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(19, responses.Count(r => r.StatusCode == HttpStatusCode.OK));

        var ids = new HashSet<Guid>();
        foreach (var response in responses)
        {
            var body = await response.Content.ReadFromJsonAsync<PaymentResponse>(JsonOptions);
            ids.Add(body!.Id);
        }

        Assert.Single(ids);
    }

    private async Task<HttpResponseMessage> PostPaymentAsync(string idempotencyKey, decimal amount, string currency)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new CreatePaymentRequest(amount, currency))
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);

        return await _client.SendAsync(request);
    }
}
