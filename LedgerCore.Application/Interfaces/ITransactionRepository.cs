using LedgerCore.Application.DTOs;
using LedgerCore.Domain.Entities;

namespace LedgerCore.Application.Interfaces
{
    public interface ITransactionRepository
    {
        Task<Transaction?> GetByIdAsync(Guid id);
        Task<Transaction?> GetByIdempotencyKeyAsync(string idempotencyKey);
        Task<(IReadOnlyList<Transaction> Items, int TotalCount)> GetPagedByWalletIdAsync(Guid walletId, TransactionFilterDto filter);
        Task AddAsync(Transaction transaction);
    }
}
