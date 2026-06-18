using Dapper;
using System.Data;
using TransactionIngestion.Api.Domain;

namespace TransactionIngestion.Api.Persistence;

public sealed class TransactionRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public TransactionRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public IDbConnection OpenConnection() => _connectionFactory.CreateConnection();

    public async Task<Transaction?> GetWithLockAsync(Guid transactionId, IDbConnection connection, IDbTransaction transaction)
    {
        const string sql = """
            SELECT id, transaction_id, provider, amount, currency, timestamp, metadata, created_at
            FROM transactions
            WHERE transaction_id = @TransactionId
            FOR UPDATE
            """;

        return await connection.QuerySingleOrDefaultAsync<Transaction>(
            sql,
            new { TransactionId = transactionId },
            transaction);
    }

    public async Task InsertTransactionAsync(Transaction tx, IDbConnection connection, IDbTransaction transaction)
    {
        const string sql = """
            INSERT INTO transactions (id, transaction_id, provider, amount, currency, timestamp, metadata, created_at)
            VALUES (@Id, @TransactionId, @Provider, @Amount, @Currency, @Timestamp, @Metadata::jsonb, @CreatedAt)
            """;

        await connection.ExecuteAsync(sql, tx, transaction);
    }

    public async Task InsertDerivedAsync(DerivedTransaction derived, IDbConnection connection, IDbTransaction transaction)
    {
        const string sql = """
            INSERT INTO derived_transactions (id, transaction_id, original_amount, original_currency, converted_amount, base_currency, exchange_rate, created_at)
            VALUES (@Id, @TransactionId, @OriginalAmount, @OriginalCurrency, @ConvertedAmount, @BaseCurrency, @ExchangeRate, @CreatedAt)
            """;

        await connection.ExecuteAsync(sql, derived, transaction);
    }

    public async Task<DerivedTransaction?> GetDerivedAsync(Guid transactionId, IDbConnection connection, IDbTransaction transaction)
    {
        const string sql = """
            SELECT id, transaction_id, original_amount, original_currency, converted_amount, base_currency, exchange_rate, created_at
            FROM derived_transactions
            WHERE transaction_id = @TransactionId
            """;

        return await connection.QuerySingleOrDefaultAsync<DerivedTransaction>(
            sql,
            new { TransactionId = transactionId },
            transaction);
    }
}
