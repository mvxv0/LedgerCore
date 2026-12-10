using LedgerCore.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Text;

namespace LedgerCore.Application.Interfaces
{
    public interface IWalletRepository
    {
        Task<Wallet?> GetByIdAsync(Guid id);
        Task<IEnumerable<Wallet>> GetByUserIdAsync(Guid userId);
        Task AddAsync(Wallet wallet);

        // tracked ucitavanje bez lock-a - za optimisticko zakljucavanje (EF prati promene i xmin)
        Task<Wallet?> GetByIdTrackedAsync(Guid id);

        // pesimisticko zakljucavanje reda (SELECT ... FOR UPDATE) - poziva se SAMO unutar otvorene DB transakcije
        Task<Wallet?> GetByIdForUpdateAsync(Guid id);
    }
}
