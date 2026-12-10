using LedgerCore.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace LedgerCore.Application.DTOs
{
    public class TransactionFilterDto : IValidatableObject
    {
        [Range(1, int.MaxValue, ErrorMessage = "Page must be at least 1.")]
        public int Page { get; set; } = 1;

        // gornja granica stiti bazu i memoriju od zahteva tipa pageSize=1000000
        [Range(1, 100, ErrorMessage = "PageSize must be between 1 and 100.")]
        public int PageSize { get; set; } = 20;

        public TransactionType? Type { get; set; }
        public TransactionStatus? Status { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (From.HasValue && To.HasValue && From.Value > To.Value)
            {
                yield return new ValidationResult(
                    "'From' date must be earlier than or equal to 'To' date.",
                    [nameof(From), nameof(To)]);
            }
        }
    }
}
