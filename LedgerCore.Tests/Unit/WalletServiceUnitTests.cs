using LedgerCore.Application.DTOs;
using LedgerCore.Application.Exceptions;
using LedgerCore.Application.Interfaces;
using LedgerCore.Application.Services;
using LedgerCore.Domain.Entities;
using LedgerCore.Domain.Enums;
using Moq;

namespace LedgerCore.Tests.Unit
{
    // Unit testovi izoluju WalletService od prave baze pomocu mock-ova (Moq).
    // Brzi su (milisekunde) i proveravaju poslovna pravila, validaciju, retry i rollback logiku.
    public class WalletServiceUnitTests
    {
        private readonly Mock<IWalletRepository> _walletRepo = new();
        private readonly Mock<ITransactionRepository> _txRepo = new();
        private readonly Mock<IUnitOfWork> _uow = new();
        private readonly WalletService _sut; // System Under Test

        public WalletServiceUnitTests()
        {
            _sut = new WalletService(_walletRepo.Object, _txRepo.Object, _uow.Object);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-50)]
        [InlineData(10.555)]
        public async Task Deposit_InvalidAmount_ThrowsInvalidAmountException(decimal invalidAmount)
        {
            var dto = new DepositDto
            {
                WalletId = Guid.NewGuid(),
                Amount = invalidAmount,
                IdempotencyKey = Guid.NewGuid().ToString()
            };

            await Assert.ThrowsAsync<InvalidAmountException>(() => _sut.DepositAsync(dto));

            // ne sme ni da pipne bazu ako je iznos neispravan
            _walletRepo.Verify(r => r.GetByIdTrackedAsync(It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task Deposit_WalletNotFound_ThrowsWalletNotFoundException()
        {
            var walletId = Guid.NewGuid();
            _walletRepo.Setup(r => r.GetByIdTrackedAsync(walletId)).ReturnsAsync((Wallet?)null);

            var dto = new DepositDto
            {
                WalletId = walletId,
                Amount = 100m,
                IdempotencyKey = Guid.NewGuid().ToString()
            };

            await Assert.ThrowsAsync<WalletNotFoundException>(() => _sut.DepositAsync(dto));
        }

        [Fact]
        public async Task Deposit_RepeatedIdempotencyKey_ReturnsExistingWithoutModifyingBalance()
        {
            var walletId = Guid.NewGuid();
            var key = Guid.NewGuid().ToString();
            var existingTx = new Transaction
            {
                Id = Guid.NewGuid(),
                DestinationWalletId = walletId,
                Amount = 250m,
                Type = TransactionType.Deposit,
                Status = TransactionStatus.Completed,
                IdempotencyKey = key
            };

            _txRepo.Setup(r => r.GetByIdempotencyKeyAsync(key)).ReturnsAsync(existingTx);

            var result = await _sut.DepositAsync(new DepositDto
            {
                WalletId = walletId,
                Amount = 250m,
                IdempotencyKey = key
            });

            Assert.Equal(existingTx.Id, result.Id);
            Assert.Equal(250m, result.Amount);
            _uow.Verify(u => u.SaveChangesAsync(), Times.Never);
        }

        [Fact]
        public async Task Deposit_SameIdempotencyKeyWithDifferentAmount_ThrowsIdempotencyConflictException()
        {
            var walletId = Guid.NewGuid();
            var key = Guid.NewGuid().ToString();
            _txRepo.Setup(r => r.GetByIdempotencyKeyAsync(key)).ReturnsAsync(new Transaction
            {
                DestinationWalletId = walletId,
                Amount = 100m,
                Type = TransactionType.Deposit,
                Status = TransactionStatus.Completed,
                IdempotencyKey = key
            });

            await Assert.ThrowsAsync<IdempotencyConflictException>(() => _sut.DepositAsync(new DepositDto
            {
                WalletId = walletId,
                Amount = 999m, // drugaciji iznos za isti kljuc!
                IdempotencyKey = key
            }));
        }

        [Fact]
        public async Task Deposit_OptimisticConcurrencyConflict_RetriesAndSucceeds()
        {
            var wallet = new Wallet { Id = Guid.NewGuid(), Balance = 100m, Currency = "RSD" };
            var key = Guid.NewGuid().ToString();

            _walletRepo.Setup(r => r.GetByIdTrackedAsync(wallet.Id)).ReturnsAsync(wallet);

            // prvi SaveChanges baca ConcurrencyConflictException, drugi uspeva
            var callCount = 0;
            _uow.Setup(u => u.SaveChangesAsync()).Returns(() =>
            {
                callCount++;
                if (callCount == 1)
                    throw new ConcurrencyConflictException();
                return Task.CompletedTask;
            });

            var result = await _sut.DepositAsync(new DepositDto
            {
                WalletId = wallet.Id,
                Amount = 50m,
                IdempotencyKey = key
            });

            Assert.Equal(50m, result.Amount);
            Assert.Equal(2, callCount);
            _uow.Verify(u => u.ClearChangeTracker(), Times.Once);
        }

        [Fact]
        public async Task Withdraw_InsufficientFunds_ThrowsAndRollsBack()
        {
            var wallet = new Wallet { Id = Guid.NewGuid(), Balance = 50m, Currency = "RSD" };
            _walletRepo.Setup(r => r.GetByIdForUpdateAsync(wallet.Id)).ReturnsAsync(wallet);

            var dto = new WithdrawDto
            {
                WalletId = wallet.Id,
                Amount = 100m,
                IdempotencyKey = Guid.NewGuid().ToString()
            };

            await Assert.ThrowsAsync<InsufficientFundsException>(() => _sut.WithdrawAsync(dto));

            Assert.Equal(50m, wallet.Balance);
            _uow.Verify(u => u.RollbackAsync(), Times.Once);
            _uow.Verify(u => u.CommitAsync(), Times.Never);
        }

        [Fact]
        public async Task Transfer_SameWallet_ThrowsSameWalletTransferException()
        {
            var walletId = Guid.NewGuid();

            await Assert.ThrowsAsync<SameWalletTransferException>(() => _sut.TransferAsync(new TransferDto
            {
                SourceWalletId = walletId,
                DestinationWalletId = walletId,
                Amount = 100m,
                IdempotencyKey = Guid.NewGuid().ToString()
            }));

            _uow.Verify(u => u.BeginTransactionAsync(), Times.Never);
        }

        [Fact]
        public async Task Transfer_DifferentCurrencies_ThrowsCurrencyMismatchAndRollsBack()
        {
            var source = new Wallet { Id = Guid.NewGuid(), Balance = 500m, Currency = "RSD" };
            var destination = new Wallet { Id = Guid.NewGuid(), Balance = 0m, Currency = "EUR" };

            _walletRepo.Setup(r => r.GetByIdForUpdateAsync(source.Id)).ReturnsAsync(source);
            _walletRepo.Setup(r => r.GetByIdForUpdateAsync(destination.Id)).ReturnsAsync(destination);

            await Assert.ThrowsAsync<CurrencyMismatchException>(() => _sut.TransferAsync(new TransferDto
            {
                SourceWalletId = source.Id,
                DestinationWalletId = destination.Id,
                Amount = 100m,
                IdempotencyKey = Guid.NewGuid().ToString()
            }));

            _uow.Verify(u => u.RollbackAsync(), Times.Once);
            _uow.Verify(u => u.CommitAsync(), Times.Never);
        }
    }
}
