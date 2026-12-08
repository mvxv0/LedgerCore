namespace LedgerCore.Application.Interfaces
{
    // Apstrakcija nad algoritmom za hesiranje lozinki (implementacija je BCrypt u Infrastructure sloju).
    public interface IPasswordHasher
    {
        string Hash(string password);
        bool Verify(string password, string passwordHash);
    }
}
