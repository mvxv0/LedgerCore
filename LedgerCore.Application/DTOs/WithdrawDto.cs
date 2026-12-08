using LedgerCore.Application.Validation;

namespace LedgerCore.Application.DTOs
{
    public class WithdrawDto
    {
        [NotEmptyGuid]
        public Guid WalletId { get; set; }

        [MoneyAmount]
        public decimal Amount { get; set; }

        [IdempotencyKey]
        public string IdempotencyKey { get; set; } = string.Empty;
    }
}
