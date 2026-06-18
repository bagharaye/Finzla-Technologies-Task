-- DDL for transaction ingestion service

CREATE EXTENSION IF NOT EXISTS "pgcrypto";

CREATE TABLE IF NOT EXISTS transactions (
    id              UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    transaction_id  UUID        NOT NULL,
    provider        TEXT        NOT NULL,
    amount          NUMERIC(18,8) NOT NULL,
    currency        CHAR(3)     NOT NULL,
    timestamp       TIMESTAMPTZ NOT NULL,
    metadata        JSONB,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_transactions_transaction_id UNIQUE (transaction_id)
);

CREATE UNIQUE INDEX IF NOT EXISTS idx_transactions_transaction_id
    ON transactions (transaction_id);

CREATE TABLE IF NOT EXISTS derived_transactions (
    id                UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    transaction_id    UUID        NOT NULL REFERENCES transactions (transaction_id),
    original_amount   NUMERIC(18,8) NOT NULL,
    original_currency CHAR(3)     NOT NULL,
    converted_amount  NUMERIC(18,8) NOT NULL,
    base_currency     CHAR(3)     NOT NULL DEFAULT 'NGN',
    exchange_rate     NUMERIC(18,8) NOT NULL,
    created_at        TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
