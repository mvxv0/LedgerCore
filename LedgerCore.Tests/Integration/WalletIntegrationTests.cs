using LedgerCore.Application.DTOs;
using LedgerCore.Application.Interfaces;
using LedgerCore.Application.Services;
using LedgerCore.Domain.Entities;
using LedgerCore.Domain.Enums;
using LedgerCore.Infrastructure.Data;
using LedgerCore.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LedgerCore.Tests.Integration
{
    // Integracioni testovi prolaze kroz ceo stack: HTTP -> Controller -> Middleware -> Service -> EF Core -> pravi PostgreSQL.
    public class WalletIntegrationTests : IClassFixture<PostgresWebAppFactory>
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly PostgresWebAppFactory _factory;
        private readonly HttpClient _client;

        public WalletIntegrationTests(PostgresWebAppFactory factory)
        {
            _factory = factory;
            _client = factory.CreateClient();
        }

        [Fact]
        public async Task EndToEnd_RegisterDepositWithdrawTransfer_AndTransactionHistory()
        {
            var walletA = await CreateWalletAsync(initialDeposit: 1000m);
            var walletB = await CreateWalletAsync(initialDeposit: 0m);

            // Withdraw 200 sa A -> 800
            var withdrawResp = await _client.PostAsJsonAsync("/api/wallets/withdraw", new WithdrawDto
            {
                WalletId = walletA.Id,
                Amount = 200m,
                IdempotencyKey = Guid.NewGuid().ToString()
            });
            Assert.Equal(HttpStatusCode.OK, withdrawResp.StatusCode);

            // Transfer 300 sa A na B -> A=500, B=300
            var transferResp = await _client.PostAsJsonAsync("/api/wallets/transfer", new TransferDto
            {
                SourceWalletId = walletA.Id,
                DestinationWalletId = walletB.Id,
                Amount = 300m,
                IdempotencyKey = Guid.NewGuid().ToString()
            });
            Assert.Equal(HttpStatusCode.OK, transferResp.StatusCode);

            Assert.Equal(500m, (await GetWalletAsync(walletA.Id)).Balance);
            Assert.Equal(300m, (await GetWalletAsync(walletB.Id)).Balance);

            // Istorija za A: 3 transakcije (Deposit, Withdraw, Transfer), trazimo stranu 1 po 2 stavke
            var history = await _client.GetFromJsonAsync<PagedResultDto<TransactionResponseDto>>(
                $"/api/wallets/{walletA.Id}/transactions?page=1&pageSize=2", JsonOptions);

            Assert.NotNull(history);
            Assert.Equal(3, history!.TotalCount);
            Assert.Equal(2, history.TotalPages);
            Assert.True(history.HasNextPage);
            Assert.Equal(2, history.Items.Count);

            // Filtriranje samo po tipu Transfer
            var transfersOnly = await _client.GetFromJsonAsync<PagedResultDto<TransactionResponseDto>>(
                $"/api/wallets/{walletA.Id}/transactions?type=Transfer", JsonOptions);

            Assert.NotNull(transfersOnly);
            Assert.Single(transfersOnly!.Items);
            Assert.Equal(TransactionType.Transfer, transfersOnly.Items[0].Type);
        }

        [Fact]
        public async Task Idempotency_RepeatedRequestReturnsSameResult_DifferentAmountReturns409()
        {
            var wallet = await CreateWalletAsync(initialDeposit: 0m);
            var key = Guid.NewGuid().ToString();

            var first = await _client.PostAsJsonAsync("/api/wallets/deposit", new DepositDto
            {
                WalletId = wallet.Id,
                Amount = 500m,
                IdempotencyKey = key
            });
            var second = await _client.PostAsJsonAsync("/api/wallets/deposit", new DepositDto
            {
                WalletId = wallet.Id,
                Amount = 500m,
                IdempotencyKey = key
            });

            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            Assert.Equal(HttpStatusCode.OK, second.StatusCode);

            var tx1 = await first.Content.ReadFromJsonAsync<TransactionResponseDto>(JsonOptions);
            var tx2 = await second.Content.ReadFromJsonAsync<TransactionResponseDto>(JsonOptions);
            Assert.Equal(tx1!.Id, tx2!.Id);

            // novac je dodat samo JEDNOM
            Assert.Equal(500m, (await GetWalletAsync(wallet.Id)).Balance);

            // isti kljuc sa drugacijim iznosom -> 409 Conflict
            var conflict = await _client.PostAsJsonAsync("/api/wallets/deposit", new DepositDto
            {
                WalletId = wallet.Id,
                Amount = 999m,
                IdempotencyKey = key
            });
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        }

        [Fact]
        public async Task Concurrency_Withdraw_50ParallelRequestsOf100From1000_Exactly10SucceedAndBalanceIsZero()
        {
            var wallet = await CreateWalletAsync(initialDeposit: 1000m);

            // 50 paralelnih isplata po 100 sa stanja 1000
            var tasks = Enumerable.Range(0, 50).Select(_ =>
                _client.PostAsJsonAsync("/api/wallets/withdraw", new WithdrawDto
                {
                    WalletId = wallet.Id,
                    Amount = 100m,
                    IdempotencyKey = Guid.NewGuid().ToString()
                }));

            var responses = await Task.WhenAll(tasks);

            var succeeded = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
            var rejected = responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity);

            Assert.Equal(10, succeeded);
            Assert.Equal(40, rejected);

            var finalWallet = await GetWalletAsync(wallet.Id);
            Assert.Equal(0m, finalWallet.Balance);
        }

        [Fact]
        public async Task Concurrency_Deposit_OptimisticLocking_NeverLosesUpdates()
        {
            var wallet = await CreateWalletAsync(initialDeposit: 0m);

            // 15 paralelnih uplata po 100 -> svaka ili uspe (200) ili posle 3 retry-ja vrati 409, NIKAD 500 ni lost update
            var tasks = Enumerable.Range(0, 15).Select(_ =>
                _client.PostAsJsonAsync("/api/wallets/deposit", new DepositDto
                {
                    WalletId = wallet.Id,
                    Amount = 100m,
                    IdempotencyKey = Guid.NewGuid().ToString()
                }));

            var responses = await Task.WhenAll(tasks);

            Assert.All(responses, r =>
                Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict,
                    $"Unexpected status code: {r.StatusCode}"));

            var succeeded = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
            Assert.True(succeeded > 0);

            // kljucna invarijanta: balans u bazi je tacno jednak broju uspesnih uplata * 100
            var finalWallet = await GetWalletAsync(wallet.Id);
            Assert.Equal(succeeded * 100m, finalWallet.Balance);
        }

        [Fact]
        public async Task Concurrency_Transfer_CrossTransfers_NoDeadlockAndTotalMoneyConserved()
        {
            var walletA = await CreateWalletAsync(initialDeposit: 10_000m);
            var walletB = await CreateWalletAsync(initialDeposit: 10_000m);

            // 20 transfera A->B i 20 transfera B->A u ISTO VREME (bez sortiranja Guid-ova ovo bi izazvalo deadlock)
            var aToB = Enumerable.Range(0, 20).Select(_ =>
                _client.PostAsJsonAsync("/api/wallets/transfer", new TransferDto
                {
                    SourceWalletId = walletA.Id,
                    DestinationWalletId = walletB.Id,
                    Amount = 10m,
                    IdempotencyKey = Guid.NewGuid().ToString()
                }));

            var bToA = Enumerable.Range(0, 20).Select(_ =>
                _client.PostAsJsonAsync("/api/wallets/transfer", new TransferDto
                {
                    SourceWalletId = walletB.Id,
                    DestinationWalletId = walletA.Id,
                    Amount = 10m,
                    IdempotencyKey = Guid.NewGuid().ToString()
                }));

            var responses = await Task.WhenAll(aToB.Concat(bToA));

            Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

            var finalA = await GetWalletAsync(walletA.Id);
            var finalB = await GetWalletAsync(walletB.Id);

            Assert.Equal(10_000m, finalA.Balance);
            Assert.Equal(10_000m, finalB.Balance);
            Assert.Equal(20_000m, finalA.Balance + finalB.Balance);
        }

        [Fact]
        public async Task Rollback_SimulatedFailureMidTransfer_LeavesBothWalletsUnchanged()
        {
            var walletA = await CreateWalletAsync(initialDeposit: 1000m);
            var walletB = await CreateWalletAsync(initialDeposit: 500m);

            // otvaramo pravi DbContext ka testnom PostgreSQL-u, ali ubacujemo repozitorijum koji puca pri upisu transakcije
            var options = new DbContextOptionsBuilder<LedgerCoreDbContext>()
                .UseNpgsql(_factory.ConnectionString)
                .Options;

            await using var db = new LedgerCoreDbContext(options);
            var service = new WalletService(
                new WalletRepository(db),
                new FailingOnAddTransactionRepository(new TransactionRepository(db)),
                new UnitOfWork(db));

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.TransferAsync(new TransferDto
            {
                SourceWalletId = walletA.Id,
                DestinationWalletId = walletB.Id,
                Amount = 400m,
                IdempotencyKey = Guid.NewGuid().ToString()
            }));

            // proveravamo kroz HTTP (novi DbContext) da su oba stanja ostala netaknuta u bazi
            Assert.Equal(1000m, (await GetWalletAsync(walletA.Id)).Balance);
            Assert.Equal(500m, (await GetWalletAsync(walletB.Id)).Balance);
        }

        // -----------------------------------------------------------------------------------------
        // Pomocne metode
        // -----------------------------------------------------------------------------------------

        private async Task<WalletResponseDto> CreateWalletAsync(decimal initialDeposit)
        {
            var suffix = Guid.NewGuid().ToString("N")[..10];
            var registerResp = await _client.PostAsJsonAsync("/api/users/register", new RegisterUserDto
            {
                Username = $"user_{suffix}",
                Email = $"user_{suffix}@test.com",
                Password = "Password123"
            });
            registerResp.EnsureSuccessStatusCode();

            var user = await registerResp.Content.ReadFromJsonAsync<UserResponseDto>(JsonOptions);
            var wallets = await _client.GetFromJsonAsync<List<WalletResponseDto>>(
                $"/api/wallets/user/{user!.Id}", JsonOptions);
            var wallet = Assert.Single(wallets!);

            if (initialDeposit > 0)
            {
                var depResp = await _client.PostAsJsonAsync("/api/wallets/deposit", new DepositDto
                {
                    WalletId = wallet.Id,
                    Amount = initialDeposit,
                    IdempotencyKey = Guid.NewGuid().ToString()
                });
                depResp.EnsureSuccessStatusCode();
                wallet = await GetWalletAsync(wallet.Id);
            }

            return wallet;
        }

        private async Task<WalletResponseDto> GetWalletAsync(Guid walletId)
        {
            var wallet = await _client.GetFromJsonAsync<WalletResponseDto>($"/api/wallets/{walletId}", JsonOptions);
            return wallet!;
        }

        // Dekorator koji delegira sve pozive pravom repozitorijumu, osim AddAsync gde simulira pad na pola transfera
        private sealed class FailingOnAddTransactionRepository(ITransactionRepository inner) : ITransactionRepository
        {
            public Task<Transaction?> GetByIdAsync(Guid id) => inner.GetByIdAsync(id);
            public Task<Transaction?> GetByIdempotencyKeyAsync(string key) => inner.GetByIdempotencyKeyAsync(key);
            public Task<(IReadOnlyList<Transaction> Items, int TotalCount)> GetPagedByWalletIdAsync(Guid walletId, TransactionFilterDto filter) =>
                inner.GetPagedByWalletIdAsync(walletId, filter);
            public Task AddAsync(Transaction transaction) =>
                throw new InvalidOperationException("Simulated failure after debiting source wallet.");
        }
    }
}
