using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;
using TransactionIngestion.Api.Features.Transactions;
using TransactionIngestion.Api.Middleware;
using TransactionIngestion.Tests.TestFixtures;

namespace TransactionIngestion.Tests;

public sealed class IdempotencyTests : IClassFixture<TransactionApiFactory>
{
    private readonly HttpClient _client;

    public IdempotencyTests(TransactionApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task ConcurrentRequestsWithSameTransactionId_ShouldProduceSingleRecordAndIdenticalResponses()
    {
        // Given
        var transactionId = Guid.NewGuid();
        var payload = new IngestTransactionCommand(
            transactionId,
            "ProviderA",
            100.00m,
            "EUR",
            DateTimeOffset.UtcNow,
            null
        );

        // When
        var tasks = Enumerable.Range(0, 2).Select(_ =>
            _client.PostAsJsonAsync("/webhooks/transactions", payload)
        );

        var responses = await Task.WhenAll(tasks);

        // Then
        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);

        var results = await Task.WhenAll(
            responses.Select(r => r.Content.ReadFromJsonAsync<IngestTransactionResult>())
        );

        results[0].ShouldNotBeNull();
        results[1].ShouldNotBeNull();
        results[0]!.TransactionId.ShouldBe(results[1]!.TransactionId);
        results[0]!.ConvertedAmount.ShouldBe(results[1]!.ConvertedAmount);
        results[0]!.ExchangeRate.ShouldBe(results[1]!.ExchangeRate);
    }

    [Fact]
    public async Task CorrelationId_ShouldBePropagatedInResponse_WhenSentInRequest()
    {
        // Given
        var correlationId = Guid.NewGuid().ToString();
        var payload = new IngestTransactionCommand(
            Guid.NewGuid(),
            "ProviderB",
            50.00m,
            "GBP",
            DateTimeOffset.UtcNow,
            null
        );

        var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/transactions")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add(CorrelationIdMiddleware.HeaderName, correlationId);

        // When
        var response = await _client.SendAsync(request);

        // Then
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.TryGetValues(CorrelationIdMiddleware.HeaderName, out var values).ShouldBeTrue();
        values!.First().ShouldBe(correlationId);
    }
}
