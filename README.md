# Transaction Ingestion Webhook Service

A production-ready .NET 8 minimal API that ingests transaction webhooks, enforces idempotency via row-level locking, computes currency-converted derived records, and returns structured results.

---

## Running Locally

```bash
# Requires Docker (for PostgreSQL) and .NET 8 SDK

docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=transactions postgres:16-alpine

cd src/TransactionIngestion.Api
dotnet run
```

Apply the schema from `src/TransactionIngestion.Api/Persistence/Schema.sql` against your local database before the first run.

---

## Running Tests

```bash
# Docker must be running (Testcontainers spins up Postgres automatically)
dotnet test
```

---

## POST /webhooks/transactions

**Request**
```json
{
  "transactionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "provider": "StripeWebhook",
  "amount": 150.00,
  "currency": "EUR",
  "timestamp": "2024-01-15T10:30:00Z",
  "metadata": { "orderId": "ORD-001" }
}
```

**200 OK Response**
```json
{
  "transactionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "originalAmount": 150.00,
  "originalCurrency": "EUR",
  "convertedAmount": 247500.00,
  "baseCurrency": "NGN",
  "exchangeRate": 1650.00,
  "timestamp": "2024-01-15T10:30:00Z"
}
```

**400 Bad Request Response**
```json
{
  "errors": {
    "Amount": ["amount must be greater than zero."],
    "Currency": ["currency must be one of: EUR, GBP, JPY, USD."]
  }
}
```

Supported currencies: `EUR`, `GBP`, `JPY`, `USD`, `NGN`.

---

## Architecture

### MediatR CQRS Pipeline
All webhook handling flows through a MediatR `IRequestHandler`. A `ValidationBehavior<TRequest, TResponse>` pipeline behaviour runs FluentValidation before the handler is ever reached, keeping the handler free of validation noise.

### Dapper + Raw SQL
Dapper is used instead of EF Core for explicit, readable SQL. Given the small, stable schema (two tables, no migrations needed at runtime) EF Core's overhead and abstraction are not justified. Raw SQL also makes the locking semantics (`SELECT ... FOR UPDATE`) transparent rather than hidden behind LINQ expression trees.

### Row-Level Locking Idempotency
On every ingest request the handler opens a `READ COMMITTED` transaction and immediately issues `SELECT ... FOR UPDATE` on `transactions` for the given `transactionId`. If a row is found the already-computed derived record is returned unchanged. If no row exists, the raw transaction and derived record are inserted in the same transaction, then committed. Because the lock is held from read through write, two concurrent requests for the same `transactionId` cannot both insert — the second waits, finds the row already committed by the first, and returns the existing result.

### CorrelationId Middleware
`CorrelationIdMiddleware` runs first in the pipeline. It reads `X-Correlation-Id` from the incoming request header (or generates a new `Guid` if absent), stores it in `HttpContext.Items`, pushes it onto Serilog's `LogContext` via `LogContext.PushProperty`, and echoes it back in the response header. Every log line for the duration of that request will carry the correlation ID automatically.

---

## Assumptions

1. **Exchange rates are static** — rates are hardcoded in a dictionary inside the handler. A production system would source these from a live feed, but for this demo the values are fixed at build time.
2. **Provider sends UTC timestamps** — all `timestamp` values are stored and returned as `TIMESTAMPTZ`; no timezone conversion is applied.
3. **`transactionId` is globally unique** — the uniqueness contract is owned by the upstream provider. The service enforces it at the database level via a `UNIQUE` constraint and relies on it for idempotency.

---

## Key Decisions

### 1 — `SELECT … FOR UPDATE` vs `ON CONFLICT DO NOTHING`
`ON CONFLICT DO NOTHING` silently discards the conflicting insert and returns no row, making it impossible to distinguish "already processed" from "insert failed for another reason". It also creates a race between the INSERT and a subsequent SELECT to fetch the derived record. `SELECT ... FOR UPDATE` acquires the lock before any write happens, giving deterministic read-then-write semantics that are safe even when the derived computation has external side effects.

### 2 — Dapper over EF Core
EF Core is valuable for complex domain models with rich relationships. This service has two flat tables and a single write path. Dapper keeps the data layer to ~60 lines of explicit SQL with zero ORM ceremony, and the locking query is written exactly as intended without relying on EF Core query hints or raw SQL escape hatches.

---

## Rejected Alternative

**Redis distributed locks** were considered for idempotency. Rejected because they add an infrastructure dependency (Redis cluster, connection management, TTL tuning) for a problem that is already solved atomically within the existing PostgreSQL transaction. A database lock is co-located with the data it protects and requires no additional service.

---

## Failure Scenario

**Database connection pool exhaustion under high load.** Under a sudden spike the Npgsql pool may be fully occupied, causing new requests to queue or time out. Mitigation: the idempotency guarantee means the webhook provider can safely retry with exponential back-off — duplicate deliveries will return the same result without re-processing. On the infrastructure side, pool size is tunable via the connection string (`Maximum Pool Size`) and ECS Fargate auto-scaling can add API replicas horizontally.

---

## AWS Deployment

| Concern | Solution |
|---|---|
| **Hosting** | ECS Fargate — serverless container management, no patching, scales to zero |
| **Database** | Amazon RDS PostgreSQL 16, private subnet, security group allowing only ECS task SG on port 5432 |
| **Secrets** | AWS Systems Manager Parameter Store for connection string; Secrets Manager for HMAC shared secret |
| **Logging** | Serilog console sink → ECS stdout → CloudWatch Logs. CloudWatch Alarms on `5xx` error rate and P99 latency |
| **Webhook security** | HMAC-SHA256 `X-Signature` header verified in middleware before the request reaches any handler; invalid signature → `401 Unauthorized` |

---

## CI/CD Pipeline

```yaml
name: CI/CD

on:
  push:
    branches: [main]

jobs:
  build-test-deploy:
    runs-on: ubuntu-latest
    services:
      postgres:
        image: postgres:16-alpine
        env:
          POSTGRES_PASSWORD: postgres
          POSTGRES_DB: transactions_test
        ports: ["5432:5432"]

    steps:
      - uses: actions/checkout@v4

      - name: Setup .NET
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: 8.x

      - name: Build
        run: dotnet build --configuration Release

      - name: Test
        run: dotnet test --configuration Release --no-build

      - name: Docker build
        run: docker build -t transaction-ingestion:${{ github.sha }} .

      - name: Push to ECR
        run: |
          aws ecr get-login-password | docker login --username AWS --password-stdin $ECR_REGISTRY
          docker tag transaction-ingestion:${{ github.sha }} $ECR_REGISTRY/$ECR_REPO:${{ github.sha }}
          docker push $ECR_REGISTRY/$ECR_REPO:${{ github.sha }}
        env:
          ECR_REGISTRY: ${{ secrets.ECR_REGISTRY }}
          ECR_REPO: transaction-ingestion

      - name: Deploy to ECS
        run: |
          aws ecs update-service \
            --cluster production \
            --service transaction-ingestion \
            --force-new-deployment
```
