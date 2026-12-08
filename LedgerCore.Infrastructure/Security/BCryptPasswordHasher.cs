using LedgerCore.Application.Interfaces;

namespace LedgerCore.Infrastructure.Security
{
    public class BCryptPasswordHasher : IPasswordHasher
    {
        // work factor - svako povecanje za 1 duplira vreme hesiranja (zastita od brute-force napada)
        private const int WorkFactor = 12;

        public string Hash(string password) =>
            BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);

        public bool Verify(string password, string passwordHash) =>
            BCrypt.Net.BCrypt.Verify(password, passwordHash);
    }
}
