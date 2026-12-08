using LedgerCore.Application.Validation;

namespace LedgerCore.Application.DTOs
{
    public class TransferDto
    {
        [NotEmptyGuid]
        public Guid SourceWalletId { get; set; }

        [NotEmptyGuid]
        public Guid DestinationWalletId { get; set; }

        [MoneyAmount]
        public decimal Amount { get; set; }

        [IdempotencyKey]
        public string IdempotencyKey { get; set; } = string.Empty;
    }
}
