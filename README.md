# Transaction Ingestion Webhook Service

A .NET 8 minimal API that accepts transaction webhooks, ensures idempotent processing, converts currencies, and returns a clean derived record. Built with **Dapper**, **MediatR**, and **PostgreSQL**.

---

## Architecture Overview

### MediatR CQRS Pipeline

Requests flow through a MediatR handler with a `ValidationBehavior` sitting in front of it. FluentValidation runs before the handler ever sees the request, keeping the handler clean and focused purely on business logic.

### Dapper and Raw SQL

Dapper was chosen over EF Core because the schema is small (two tables, no runtime migrations) and the queries are simple enough that raw SQL is more readable than LINQ. It also makes row-level locking explicit — writing `SELECT ... FOR UPDATE` leaves zero ambiguity about what the database is doing.

### Row-Level Locking for Idempotency

When a webhook arrives, the handler opens a `READ COMMITTED` transaction and immediately runs `SELECT ... FOR UPDATE` on the `transactions` table for that `transactionId`.

- If the row **already exists** → returns the stored derived record.
- If it **doesn't exist** → inserts both the raw transaction and the derived record within the same transaction, then commits.

Because the lock is held from the read all the way through the write, two identical requests racing each other can't both insert — the second one waits, sees the row the first one committed, and returns the same result. A `UNIQUE` constraint is also added at the database layer as a safety net in case the application layer is bypassed.

### Correlation ID Middleware

A lightweight middleware runs before everything else. It:

1. Reads `X-CorrelationId` from the incoming request (or generates a fresh GUID if the header is missing).
2. Stashes it in `HttpContext.Items`.
3. Pushes it into Serilog's log context.
4. Sends it back in the response header.

Every log line for that request automatically carries the same correlation ID — no need to thread it through method signatures manually. This makes tracing the full lifecycle of any transaction straightforward.

---

## Design Decisions

### `SELECT ... FOR UPDATE` vs `ON CONFLICT DO NOTHING`

`ON CONFLICT DO NOTHING` silently swallows duplicates and returns no row, making it impossible to distinguish "already processed" from "insert failed for another reason." It also creates a race between the insert and a follow-up select to fetch the derived record. Locking the row first with `SELECT ... FOR UPDATE` gives deterministic read-then-write behaviour that's safe even when the derived computation has side effects.

### Dapper over EF Core

EF Core shines with rich domain models and complex relationships. This service has two flat tables and a single write path. Dapper keeps the data layer to roughly 60 lines of clear SQL with zero ORM overhead.

### No Redis Distributed Locks

Redis was considered and rejected. It adds a whole extra infrastructure dependency (Redis cluster, connection management, TTL tuning) for a problem PostgreSQL already solves atomically. A database lock lives right next to the data it protects and doesn't require a separate service.

---

## Assumptions

1. **Exchange rates are static** — rates live in a hardcoded dictionary inside the handler. In production these would be pulled from a live feed.
2. **Provider sends UTC timestamps** — all timestamp values are stored and returned as `TIMESTAMPTZ`.
3. **`transactionId` is globally unique** — the uniqueness contract belongs to the upstream provider; the service enforces it with a `UNIQUE` constraint and relies on it for idempotency.

---

## Failure Handling

### Database Connection Pool Exhaustion

If traffic spikes and the Npgsql pool runs dry, new requests queue or time out. Because idempotency is baked in, the webhook provider can safely retry with exponential back-off — duplicate deliveries produce the same result without any re-processing.

Pool size is tunable via the `Maximum Pool Size` parameter in the connection string, and ECS Fargate can scale API replicas horizontally.

### Future: Queue-Based Ingestion

Current transaction volumes are modest, so the service runs a minimal synchronous handler that writes directly to the database. As volumes grow, the plan is to introduce a queue (Amazon SQS, RabbitMQ, or similar) and an **outbox pattern** to decouple ingestion from processing — ensuring no transaction is lost even if the database is temporarily unavailable.

---

## AWS Deployment

| Concern | Approach |
|---|---|
| **Hosting** | ECS Fargate — serverless containers, no patching, scales easily |
| **Database** | Amazon RDS PostgreSQL 16 in a private subnet; security group allows connections only from the ECS task security group on port 5432 |
| **Secrets** | Connection string in AWS Systems Manager Parameter Store; HMAC shared secret in Secrets Manager |
| **Logging** | Serilog writes structured logs to stdout; ECS forwards to CloudWatch Logs; CloudWatch Alarms fire on elevated 5xx error rates and P99 latency |
| **Webhook security** | Every request must carry an `HMAC-SHA256` `X-Signature` header; middleware validates the signature before the request reaches any handler — invalid requests return `401 Unauthorized` |

---

## CI/CD Pipeline

1. A push to `main` triggers the pipeline.
2. The app is compiled in Release mode.
3. Tests run against a real PostgreSQL service container — no mocking the database.
4. On passing tests, a Docker image is built and tagged with the commit SHA.
5. The image is pushed to Amazon ECR.
6. ECS is instructed to pick up the new image and deploy.