using LedgerCore.Application.DTOs;
using LedgerCore.Application.Interfaces;
using LedgerCore.Domain.Entities;
using LedgerCore.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LedgerCore.Infrastructure.Repositories
{
    public class TransactionRepository : ITransactionRepository
    {
        private readonly LedgerCoreDbContext _context;

        public TransactionRepository(LedgerCoreDbContext context)
        {
            _context = context;
        }

        public async Task<Transaction?> GetByIdAsync(Guid id)
        {
            return await _context.Transactions
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == id);
        }

        public async Task<Transaction?> GetByIdempotencyKeyAsync(string idempotencyKey)
        {
            return await _context.Transactions
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.IdempotencyKey == idempotencyKey);
        }

        public async Task<(IReadOnlyList<Transaction> Items, int TotalCount)> GetPagedByWalletIdAsync(
            Guid walletId, TransactionFilterDto filter)
        {
            // AsNoTracking - samo citamo, ne menjamo entitete, pa EF ne trosi memoriju na pracenje promena.
            // Sve provere i paginacija se prevode u SQL (baza koristi kompozitne indekse na Source/DestinationWalletId + CreatedAt).
            var query = _context.Transactions
                .AsNoTracking()
                .Where(t => t.SourceWalletId == walletId || t.DestinationWalletId == walletId);

            if (filter.Type.HasValue)
                query = query.Where(t => t.Type == filter.Type.Value);

            if (filter.Status.HasValue)
                query = query.Where(t => t.Status == filter.Status.Value);

            if (filter.From.HasValue)
            {
                var fromUtc = ToUtc(filter.From.Value);
                query = query.Where(t => t.CreatedAt >= fromUtc);
            }

            if (filter.To.HasValue)
            {
                var toUtc = ToUtc(filter.To.Value);
                query = query.Where(t => t.CreatedAt <= toUtc);
            }

            var totalCount = await query.CountAsync();

            if (totalCount == 0)
                return ([], 0);

            // ThenByDescending(Id) obezbedjuje stabilan redosled kad dve transakcije imaju isti timestamp
            var items = await query
                .OrderByDescending(t => t.CreatedAt)
                .ThenByDescending(t => t.Id)
                .Skip((filter.Page - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToListAsync();

            return (items, totalCount);
        }

        public async Task AddAsync(Transaction transaction)
        {
            await _context.Transactions.AddAsync(transaction);
        }

        // PostgreSQL (Npgsql) odbija DateTimeKind.Unspecified za kolone tipa "timestamp with time zone"
        private static DateTime ToUtc(DateTime dt) => dt.Kind switch
        {
            DateTimeKind.Utc => dt,
            DateTimeKind.Local => dt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
        };
    }
}
