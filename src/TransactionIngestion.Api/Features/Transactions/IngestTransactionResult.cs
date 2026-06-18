namespace TransactionIngestion.Api.Features.Transactions;

public sealed record IngestTransactionResult(
    Guid TransactionId,
    decimal OriginalAmount,
    string OriginalCurrency,
    decimal ConvertedAmount,
    string BaseCurrency,
    decimal ExchangeRate,
    DateTimeOffset Timestamp
);
