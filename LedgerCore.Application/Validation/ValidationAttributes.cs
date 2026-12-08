using System.ComponentModel.DataAnnotations;

namespace LedgerCore.Application.Validation
{
    // Iznos novca: veci od nule, najvise 2 decimale, ispod gornje granice.
    // Bez provere decimala, 10.555 bi prosao, a baza (numeric(18,2)) bi ga tiho zaokruzila na 10.56.
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class MoneyAmountAttribute : ValidationAttribute
    {
        public const double MaxAmount = 1_000_000_000;

        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
        {
            if (value is not decimal amount)
                return new ValidationResult("Amount is required.");

            if (amount <= 0)
                return new ValidationResult("Amount must be greater than zero.");

            if (amount > (decimal)MaxAmount)
                return new ValidationResult($"Amount must not exceed {MaxAmount:N0}.");

            if (decimal.Round(amount, 2) != amount)
                return new ValidationResult("Amount can have at most two decimal places.");

            return ValidationResult.Success;
        }
    }

    // Idempotency kljuc mora biti GUID koji generise klijent (npr. crypto.randomUUID() ili Guid.NewGuid()).
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class IdempotencyKeyAttribute : ValidationAttribute
    {
        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
        {
            if (value is not string key || !Guid.TryParse(key, out var guid) || guid == Guid.Empty)
                return new ValidationResult("IdempotencyKey is required and must be a valid, non-empty GUID.");

            return ValidationResult.Success;
        }
    }

    // Nijedan Guid identifikator ne sme biti 00000000-0000-0000-0000-000000000000
    // (to je vrednost koju dobijes kad klijent zaboravi da posalje polje).
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class NotEmptyGuidAttribute : ValidationAttribute
    {
        public NotEmptyGuidAttribute() : base("{0} is required.") { }

        public override bool IsValid(object? value) => value is Guid guid && guid != Guid.Empty;
    }
}
