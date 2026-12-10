using LedgerCore.Domain.Entities;
using Microsoft.EntityFrameworkCore;
//using System;
//using System.Collections.Generic;
//using System.Text;

namespace LedgerCore.Infrastructure.Data
{
    public class LedgerCoreDbContext : DbContext
    {

        public LedgerCoreDbContext(DbContextOptions<LedgerCoreDbContext> options) : base(options){}

        public DbSet<User> Users => Set<User>();
        public DbSet<Wallet> Wallets => Set<Wallet>();
        public DbSet<Transaction> Transactions => Set<Transaction>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // User -> Wallets (1:N)
            modelBuilder.Entity<Wallet>()
                .HasOne(w => w.User)
                .WithMany(u => u.Wallets)
                .HasForeignKey(w => w.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // Transaction -> SourceWallet (N:1), bez cascade delete
            modelBuilder.Entity<Transaction>()
                .HasOne(t => t.SourceWallet)
                .WithMany(w => w.OutgoingTransactions)
                .HasForeignKey(t => t.SourceWalletId)
                .OnDelete(DeleteBehavior.Restrict);

            // Transaction -> DestinationWallet (N:1), bez cascade delete
            modelBuilder.Entity<Transaction>()
                .HasOne(t => t.DestinationWallet)
                .WithMany(w => w.IncomingTransactions)
                .HasForeignKey(t => t.DestinationWalletId)
                .OnDelete(DeleteBehavior.Restrict);

            // Decimal precision za novac (bitno za PostgreSQL!)
            modelBuilder.Entity<Wallet>()
                .Property(w => w.Balance)
                .HasPrecision(18, 2);

            modelBuilder.Entity<Transaction>()
                .Property(t => t.Amount)
                .HasPrecision(18, 2);

            // Unique constraint na IdempotencyKey
            modelBuilder.Entity<Transaction>()
                .HasIndex(t => t.IdempotencyKey)
                .IsUnique();

            // Unique constraint na Email i Username
            modelBuilder.Entity<User>()
                .HasIndex(u => u.Email)
                .IsUnique();

            modelBuilder.Entity<User>()
                .HasIndex(u => u.Username)
                .IsUnique();

            // ---------------------------------------------------------------------------------
            // Duzine kolona - bez ovoga PostgreSQL pravi neograniceni "text"
            // ---------------------------------------------------------------------------------
            modelBuilder.Entity<User>(user =>
            {
                user.Property(u => u.Username).HasMaxLength(50);
                user.Property(u => u.Email).HasMaxLength(256);   // u kodu se normalizuje na mala slova
                user.Property(u => u.PasswordHash).HasMaxLength(100);
            });

            modelBuilder.Entity<Wallet>()
                .Property(w => w.Currency)
                .HasMaxLength(3)
                .IsFixedLength();                                  // ISO 4217: RSD, EUR, USD...

            // Optimisticko zakljucavanje: Npgsql mapira IsRowVersion() nad uint kolonom na PostgreSQL xmin.
            // EF Core automatski dodaje "AND xmin = @stara_vrednost" pri svakom UPDATE-u.
            modelBuilder.Entity<Wallet>()
                .Property(w => w.Version)
                .IsRowVersion();

            modelBuilder.Entity<Transaction>()
                .Property(t => t.IdempotencyKey)
                .HasMaxLength(64);

            // ---------------------------------------------------------------------------------
            // CHECK ogranicenja - baza sama cuva integritet, cak i ako kod ima bug
            // ---------------------------------------------------------------------------------
            modelBuilder.Entity<Wallet>()
                .ToTable(t => t.HasCheckConstraint("CK_Wallets_Balance_NonNegative", "\"Balance\" >= 0"));

            modelBuilder.Entity<Transaction>()
                .ToTable(t =>
                {
                    t.HasCheckConstraint("CK_Transactions_Amount_Positive", "\"Amount\" > 0");

                    // Deposit (0) ima samo odrediste, Withdraw (1) samo izvor, Transfer (2) oba i razlicita
                    t.HasCheckConstraint("CK_Transactions_Wallets_MatchType",
                        "(\"Type\" = 0 AND \"SourceWalletId\" IS NULL AND \"DestinationWalletId\" IS NOT NULL) OR " +
                        "(\"Type\" = 1 AND \"SourceWalletId\" IS NOT NULL AND \"DestinationWalletId\" IS NULL) OR " +
                        "(\"Type\" = 2 AND \"SourceWalletId\" IS NOT NULL AND \"DestinationWalletId\" IS NOT NULL " +
                        "AND \"SourceWalletId\" <> \"DestinationWalletId\")");
                });

            // ---------------------------------------------------------------------------------
            // Indeksi za istoriju transakcija wallet-a (WHERE WalletId = ... ORDER BY CreatedAt DESC)
            // ujedno sluze i kao indeksi stranih kljuceva, pa zamenjuju one sa jednom kolonom
            // ---------------------------------------------------------------------------------
            modelBuilder.Entity<Transaction>()
                .HasIndex(t => new { t.SourceWalletId, t.CreatedAt });

            modelBuilder.Entity<Transaction>()
                .HasIndex(t => new { t.DestinationWalletId, t.CreatedAt });
        }
    }
}
