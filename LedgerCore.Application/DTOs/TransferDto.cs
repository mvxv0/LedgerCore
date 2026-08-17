using System;
using System.Collections.Generic;
using System.Text;

namespace LedgerCore.Application.DTOs
{
    public class TransferDto
    {
        public Guid SourceWalletId { get; set; }
        public Guid DestinationWalletId { get; set; }
        public decimal Amount { get; set; }
        public string IdempotencyKey { get; set; } = string.Empty;
    }
}
