using MediatR;
using System.Data;
using System.Text.Json;
using TransactionIngestion.Api.Domain;
using TransactionIngestion.Api.Persistence;

namespace TransactionIngestion.Api.Features.Transactions;

public sealed class IngestTransactionHandler : IRequestHandler<IngestTransactionCommand, IngestTransactionResult>
{
    private static readonly Dictionary<string, decimal> ExchangeRates = new(StringComparer.OrdinalIgnoreCase)
    {
        { "EUR", 1650.00m },
        { "GBP", 1950.00m },
        { "JPY", 10.50m },
        { "USD", 1580.00m },
        { "NGN", 1.00m }
    };

    private readonly TransactionRepository _repository;
    private readonly ILogger<IngestTransactionHandler> _logger;

    public IngestTransactionHandler(TransactionRepository repository, ILogger<IngestTransactionHandler> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task<IngestTransactionResult> Handle(IngestTransactionCommand command, CancellationToken cancellationToken)
    {
        using var connection = _repository.OpenConnection();
        connection.Open();

        using var transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);

        try
        {
            var existing = await _repository.GetWithLockAsync(command.TransactionId, connection, transaction);

            if (existing is not null)
            {
                _logger.LogInformation("Idempotent hit for TransactionId {TransactionId}", command.TransactionId);

                var derived = await _repository.GetDerivedAsync(command.TransactionId, connection, transaction);
                transaction.Commit();

                return ToResult(derived!, existing.Timestamp);
            }

            if (!ExchangeRates.TryGetValue(command.Currency, out var rate))
                throw new InvalidOperationException($"Unsupported currency: {command.Currency}");

            var convertedAmount = command.Amount * rate;

            var rawTx = new Transaction
            {
                Id = Guid.NewGuid(),
                TransactionId = command.TransactionId,
                Provider = command.Provider,
                Amount = command.Amount,
                Currency = command.Currency.ToUpperInvariant(),
                Timestamp = command.Timestamp,
                Metadata = command.Metadata.HasValue ? command.Metadata.Value.GetRawText() : null,
                CreatedAt = DateTimeOffset.UtcNow
            };

            await _repository.InsertTransactionAsync(rawTx, connection, transaction);

            var derivedTx = new DerivedTransaction
            {
                Id = Guid.NewGuid(),
                TransactionId = command.TransactionId,
                OriginalAmount = command.Amount,
                OriginalCurrency = command.Currency.ToUpperInvariant(),
                ConvertedAmount = convertedAmount,
                BaseCurrency = "NGN",
                ExchangeRate = rate,
                CreatedAt = DateTimeOffset.UtcNow
            };

            await _repository.InsertDerivedAsync(derivedTx, connection, transaction);

            transaction.Commit();

            _logger.LogInformation("Transaction {TransactionId} ingested successfully", command.TransactionId);

            return ToResult(derivedTx, command.Timestamp);
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    private static IngestTransactionResult ToResult(DerivedTransaction derived, DateTimeOffset timestamp) =>
        new(
            derived.TransactionId,
            derived.OriginalAmount,
            derived.OriginalCurrency,
            derived.ConvertedAmount,
            derived.BaseCurrency,
            derived.ExchangeRate,
            timestamp
        );
}
