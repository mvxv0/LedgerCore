namespace LedgerCore.Application.Interfaces
{
    // Unit of Work je jedino mesto gde se izmene cuvaju u bazu.
    // Repozitorijumi samo citaju i dodaju entitete; svi dele isti (scoped) DbContext,
    // pa jedan SaveChangesAsync upisuje sve izmene odjednom.
    public interface IUnitOfWork
    {
        // baca UniqueConstraintViolationException ako se prekrsi jedinstveni indeks
        Task SaveChangesAsync();

        Task BeginTransactionAsync();
        Task CommitAsync();
        Task RollbackAsync();
    }
}
