using LedgerCore.Application.Interfaces;
using LedgerCore.Domain.Entities;
using LedgerCore.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Text;

namespace LedgerCore.Infrastructure.Repositories
{
    public class WalletRepository : IWalletRepository
    {
        private readonly LedgerCoreDbContext _context;

        public WalletRepository(LedgerCoreDbContext context)
        {
            _context = context;
        }

        public async Task<Wallet?> GetByIdAsync(Guid id)
        {
            return await _context.Wallets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        }

        public async Task<IEnumerable<Wallet>> GetByUserIdAsync(Guid userId)
        {
            return await _context.Wallets.AsNoTracking().Where(w => w.UserId == userId).ToListAsync();
        }

        public async Task AddAsync(Wallet wallet)
        {
            await _context.Wallets.AddAsync(wallet);
        }

        // tracked bez FOR UPDATE - koristi se kod optimistickog zakljucavanja (Deposit)
        public async Task<Wallet?> GetByIdTrackedAsync(Guid id)
        {
            return await _context.Wallets.FirstOrDefaultAsync(x => x.Id == id);
        }

        // kod transakcija - red ostaje zakljucan do Commit/Rollback, drugi FOR UPDATE nad istim redom ceka.
        // Napomena: SELECT * u PostgreSQL-u NE vraca sistemske kolone (xmin), pa moramo eksplicitno
        // navesti "SELECT *, xmin" jer EF Core mapira Wallet.Version na xmin!
        public async Task<Wallet?> GetByIdForUpdateAsync(Guid id)
        {
            return await _context.Wallets
                .FromSqlInterpolated($"SELECT *, xmin FROM \"Wallets\" WHERE \"Id\" = {id} FOR UPDATE")
                .FirstOrDefaultAsync();
        }
    }
}
