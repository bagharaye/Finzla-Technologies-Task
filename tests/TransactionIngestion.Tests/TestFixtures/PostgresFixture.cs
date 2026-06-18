using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;
using TransactionIngestion.Api.Persistence;
using Dapper;

namespace TransactionIngestion.Tests.TestFixtures;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("transactions_test")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await ApplySchemaAsync();
    }

    private async Task ApplySchemaAsync()
    {
        var factory = new DbConnectionFactory(ConnectionString);
        using var conn = factory.CreateConnection();
        conn.Open();

        await conn.ExecuteAsync("""
            CREATE EXTENSION IF NOT EXISTS "pgcrypto";

            CREATE TABLE IF NOT EXISTS transactions (
                id              UUID          PRIMARY KEY DEFAULT gen_random_uuid(),
                transaction_id  UUID          NOT NULL,
                provider        TEXT          NOT NULL,
                amount          NUMERIC(18,8) NOT NULL,
                currency        CHAR(3)       NOT NULL,
                timestamp       TIMESTAMPTZ   NOT NULL,
                metadata        JSONB,
                created_at      TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
                CONSTRAINT uq_transactions_transaction_id UNIQUE (transaction_id)
            );

            CREATE UNIQUE INDEX IF NOT EXISTS idx_transactions_transaction_id
                ON transactions (transaction_id);

            CREATE TABLE IF NOT EXISTS derived_transactions (
                id                UUID          PRIMARY KEY DEFAULT gen_random_uuid(),
                transaction_id    UUID          NOT NULL REFERENCES transactions (transaction_id),
                original_amount   NUMERIC(18,8) NOT NULL,
                original_currency CHAR(3)       NOT NULL,
                converted_amount  NUMERIC(18,8) NOT NULL,
                base_currency     CHAR(3)       NOT NULL DEFAULT 'USD',
                exchange_rate     NUMERIC(18,8) NOT NULL,
                created_at        TIMESTAMPTZ   NOT NULL DEFAULT NOW()
            );
            """);
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

public sealed class TransactionApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgresFixture _fixture = new();

    public async Task InitializeAsync() => await _fixture.InitializeAsync();

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = _fixture.ConnectionString
            });
        });
    }
}
