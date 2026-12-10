using LedgerCore.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;

namespace LedgerCore.Tests.Integration
{
    // Podize pravi PostgreSQL kontejner u Docker-u samo za vreme trajanja testova,
    // primenjuje sve EF migracije i povezuje WebApplicationFactory na tu bazu.
    // Ne koristimo InMemory/SQLite jer ne podrzavaju FOR UPDATE, xmin i PostgreSQL CHECK ogranicenja.
    public sealed class PostgresWebAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
    {
        private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("ledgercore_test")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();

        public string ConnectionString => _postgres.GetConnectionString();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");

            builder.ConfigureServices(services =>
            {
                // uklanjamo registraciju produkcione/lokalne baze i vezujemo Testcontainers PostgreSQL
                services.RemoveAll<DbContextOptions<LedgerCoreDbContext>>();
                services.RemoveAll<LedgerCoreDbContext>();

                services.AddDbContext<LedgerCoreDbContext>(options =>
                    options.UseNpgsql(ConnectionString));
            });
        }

        public async Task InitializeAsync()
        {
            await _postgres.StartAsync();

            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LedgerCoreDbContext>();
            await db.Database.MigrateAsync();
        }

        public new async Task DisposeAsync()
        {
            await base.DisposeAsync();
            await _postgres.DisposeAsync();
        }
    }
}
