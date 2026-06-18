using System.Net;
using System.Net.Http.Json;
using System.Text;
using Shouldly;
using TransactionIngestion.Tests.TestFixtures;

namespace TransactionIngestion.Tests;

public sealed class ValidationTests : IClassFixture<TransactionApiFactory>
{
    private readonly HttpClient _client;

    public ValidationTests(TransactionApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task MalformedJson_ShouldReturn400BadRequest()
    {
        // Given
        var malformedJson = new StringContent("{ this is not valid json }", Encoding.UTF8, "application/json");

        // When
        var response = await _client.PostAsync("/webhooks/transactions", malformedJson);

        // Then
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task InvalidPayload_NegativeAmount_ShouldReturn400WithErrorDetails()
    {
        // Given
        var invalidPayload = new
        {
            transactionId = Guid.NewGuid(),
            provider = "TestProvider",
            amount = -10.00m,
            currency = "USD",
            timestamp = DateTimeOffset.UtcNow
        };

        // When
        var response = await _client.PostAsJsonAsync("/webhooks/transactions", invalidPayload);

        // Then
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("amount");
    }
}
