namespace LedgerCore.Application.Interfaces
{
    // Unit of Work je jedino mesto gde se izmene cuvaju u bazu.
    // Repozitorijumi samo citaju i dodaju entitete; svi dele isti (scoped) DbContext,
    // pa jedan SaveChangesAsync upisuje sve izmene odjednom.
    public interface IUnitOfWork
    {
        // baca UniqueConstraintViolationException (23505) ili ConcurrencyConflictException (xmin konflikt)
        Task SaveChangesAsync();

        // brise sve pracene entitete iz EF memorije (koristi se pre retry-ja kod optimistickog zakljucavanja)
        void ClearChangeTracker();

        Task BeginTransactionAsync();
        Task CommitAsync();
        Task RollbackAsync();
    }
}
