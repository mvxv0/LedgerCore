using LedgerCore.Application.Exceptions;
using LedgerCore.Application.Interfaces;
using LedgerCore.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace LedgerCore.Infrastructure.Repositories
{
    public class UnitOfWork : IUnitOfWork
    {
        // PostgreSQL kod greske za krsenje UNIQUE ogranicenja
        private const string UniqueViolationSqlState = "23505";

        private readonly LedgerCoreDbContext _context;
        private IDbContextTransaction? _transaction;

        public UnitOfWork(LedgerCoreDbContext context)
        {
            _context = context;
        }

        public async Task SaveChangesAsync()
        {
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                // optimisticko zakljucavanje: 0 redova izmenjeno jer je neko drugi promenio xmin u medjuvremenu
                throw new ConcurrencyConflictException();
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: UniqueViolationSqlState } pg)
            {
                // prevodimo gresku baze u izuzetak koji Application sloj razume
                throw new UniqueConstraintViolationException(pg.ConstraintName, ex);
            }
        }

        public void ClearChangeTracker()
        {
            _context.ChangeTracker.Clear();
        }

        public async Task BeginTransactionAsync()
        {
            if (_transaction is not null)
                throw new InvalidOperationException("A transaction is already in progress.");

            _transaction = await _context.Database.BeginTransactionAsync();
        }

        public async Task CommitAsync()
        {
            if (_transaction is not null)
            {
                await _transaction.CommitAsync();
                await _transaction.DisposeAsync();
                _transaction = null;
            }
        }

        public async Task RollbackAsync()
        {
            if (_transaction is not null)
            {
                await _transaction.RollbackAsync();
                await _transaction.DisposeAsync();
                _transaction = null;
            }

            // posle rollback-a baza je vracena, ali EF i dalje "pamti" izmenjene entitete u memoriji.
            // Ciscenjem change tracker-a sprecavamo da ih neki kasniji SaveChanges slucajno upise.
            _context.ChangeTracker.Clear();
        }
    }
}
