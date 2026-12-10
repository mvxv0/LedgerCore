using LedgerCore.Application.DTOs;
using System;
using System.Collections.Generic;
using System.Text;

namespace LedgerCore.Application.Interfaces
{
    public interface IWalletService
    {
        Task<WalletResponseDto?> GetByIdAsync(Guid id);
        Task<IEnumerable<WalletResponseDto>> GetByUserIdAsync(Guid userId);
        Task<PagedResultDto<TransactionResponseDto>> GetTransactionsAsync(Guid walletId, TransactionFilterDto filter);
        Task<TransactionResponseDto> DepositAsync(DepositDto dto);

        Task<TransactionResponseDto> WithdrawAsync(WithdrawDto dto);
        Task<TransactionResponseDto> TransferAsync(TransferDto dto);
    }
}
