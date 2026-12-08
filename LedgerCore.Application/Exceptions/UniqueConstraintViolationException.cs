namespace LedgerCore.Application.Exceptions
{
    // Infrastructure sloj prevodi gresku jedinstvenog indeksa iz baze (PostgreSQL SQLSTATE 23505) u ovaj izuzetak,
    // da Application sloj ne bi morao da zna za Npgsql/EF Core.
    // ConstraintName je ime indeksa, npr. "IX_Users_Email" ili "IX_Transactions_IdempotencyKey".
    public class UniqueConstraintViolationException : Exception
    {
        public string? ConstraintName { get; }

        public UniqueConstraintViolationException(string? constraintName, Exception innerException)
            : base($"Unique constraint violation ({constraintName}).", innerException)
        {
            ConstraintName = constraintName;
        }
    }
}
