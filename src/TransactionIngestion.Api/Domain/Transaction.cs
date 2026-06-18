namespace TransactionIngestion.Api.Domain;

public sealed class Transaction
{
    public Guid Id { get; init; }
    public Guid TransactionId { get; init; }
    public string Provider { get; init; } = string.Empty;
    public decimal Amount { get; init; }
    public string Currency { get; init; } = string.Empty;
    public DateTimeOffset Timestamp { get; init; }
    public string? Metadata { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
