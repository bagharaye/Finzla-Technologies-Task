using MediatR;
using System.Text.Json;

namespace TransactionIngestion.Api.Features.Transactions;

public sealed record IngestTransactionCommand(
    Guid TransactionId,
    string Provider,
    decimal Amount,
    string Currency,
    DateTimeOffset Timestamp,
    JsonElement? Metadata
) : IRequest<IngestTransactionResult>;
