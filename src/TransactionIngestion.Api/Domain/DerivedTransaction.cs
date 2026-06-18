namespace TransactionIngestion.Api.Domain;

public sealed class DerivedTransaction
{
    public Guid Id { get; init; }
    public Guid TransactionId { get; init; }
    public decimal OriginalAmount { get; init; }
    public string OriginalCurrency { get; init; } = string.Empty;
    public decimal ConvertedAmount { get; init; }
    public string BaseCurrency { get; init; } = "NGN";
    public decimal ExchangeRate { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
