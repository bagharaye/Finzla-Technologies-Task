using FluentValidation;

namespace TransactionIngestion.Api.Features.Transactions;

public sealed class IngestTransactionValidator : AbstractValidator<IngestTransactionCommand>
{
    private static readonly HashSet<string> SupportedCurrencies = ["EUR", "GBP", "JPY", "USD", "NGN"];

    public IngestTransactionValidator()
    {
        RuleFor(x => x.TransactionId)
            .NotEmpty().WithMessage("transactionId is required.");

        RuleFor(x => x.Provider)
            .NotEmpty().WithMessage("provider is required.");

        RuleFor(x => x.Amount)
            .GreaterThan(0).WithMessage("amount must be greater than zero.");

        RuleFor(x => x.Currency)
            .NotEmpty()
            .Must(c => SupportedCurrencies.Contains(c.ToUpperInvariant()))
            .WithMessage($"currency must be one of: {string.Join(", ", SupportedCurrencies)}.");

        RuleFor(x => x.Timestamp)
            .NotEmpty().WithMessage("timestamp is required.");
    }
}
