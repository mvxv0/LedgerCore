using LedgerCore.Application.DTOs;
using LedgerCore.Application.Exceptions;
using LedgerCore.Application.Interfaces;
using LedgerCore.Application.Mappers;
using LedgerCore.Domain.Entities;
using LedgerCore.Domain.Enums;
using System;
using System.Collections.Generic;
using System.Text;

namespace LedgerCore.Application.Services
{
    public class WalletService : IWalletService
    {
        private readonly IWalletRepository _walletRepository;
        private readonly ITransactionRepository _transactionRepository;
        private readonly IUnitOfWork _unitOfWork;

        public WalletService(IWalletRepository walletRepository, ITransactionRepository transactionRepository, IUnitOfWork unitOfWork)
        {
            _walletRepository = walletRepository;
            _transactionRepository = transactionRepository;
            _unitOfWork = unitOfWork;
        }

        public async Task<WalletResponseDto?> GetByIdAsync(Guid id)
        {
            var wallet = await _walletRepository.GetByIdAsync(id);
            return wallet?.ToWalletResponseDto();
        }

        public async Task<IEnumerable<WalletResponseDto>> GetByUserIdAsync(Guid userId)
        {
            var wallets = await _walletRepository.GetByUserIdAsync(userId);
            return wallets.Select(w => w.ToWalletResponseDto());
        }

        //deposit
        public async Task<TransactionResponseDto> DepositAsync(DepositDto dto)
        {
            if (dto.Amount <= 0)
                throw new InvalidAmountException("The payment amount must be greater than zero.");

            var existing = await _transactionRepository.GetByIdempotencyKeyAsync(dto.IdempotencyKey);
            if (existing is not null)
                return existing.ToTransactionResponseDto();

            var wallet = await _walletRepository.GetByIdAsync(dto.WalletId);
            if (wallet is null)
                throw new WalletNotFoundException(dto.WalletId);

            var transaction = new Transaction
            {
                DestinationWalletId = wallet.Id,
                Amount = dto.Amount,
                Type = TransactionType.Deposit,
                Status = TransactionStatus.Completed,
                IdempotencyKey = dto.IdempotencyKey,
                CompletedAt = DateTime.UtcNow
            };

            wallet.Balance += dto.Amount;

            await _transactionRepository.AddAsync(transaction);
            await _transactionRepository.SaveChangesAsync();

            return transaction.ToTransactionResponseDto();
        }

        //withdraw
        public async Task<TransactionResponseDto> WithdrawAsync(WithdrawDto dto)
        {
            if (dto.Amount <= 0)
                throw new InvalidAmountException("Iznos isplate mora biti veci od nule.");

            var existing = await _transactionRepository.GetByIdempotencyKeyAsync(dto.IdempotencyKey);
            if (existing is not null)
                return existing.ToTransactionResponseDto();

            var wallet = await _walletRepository.GetByIdAsync(dto.WalletId);
            if (wallet is null)
                throw new WalletNotFoundException(dto.WalletId);

            if (wallet.Balance < dto.Amount)
                throw new InsufficientFundsException(dto.WalletId);

            var transaction = new Transaction
            {
                SourceWalletId = wallet.Id,
                Amount = dto.Amount,
                Type = TransactionType.Withdraw,
                Status = TransactionStatus.Completed,
                IdempotencyKey = dto.IdempotencyKey,
                CompletedAt = DateTime.UtcNow
            };

            wallet.Balance -= dto.Amount;

            await _transactionRepository.AddAsync(transaction);
            await _transactionRepository.SaveChangesAsync();

            return transaction.ToTransactionResponseDto();
        }

        public async Task<TransactionResponseDto> TransferAsync(TransferDto dto)
        {
            // osnovna validacija ulaza (ne dira bazu, radi se prva)
            if (dto.Amount <= 0)
                throw new InvalidAmountException("Iznos transfera mora biti veci od nule.");

            if (dto.SourceWalletId == dto.DestinationWalletId)
                throw new InvalidAmountException("Ne mozes prebaciti novac na isti wallet.");

            // idempotentnost - ako je ovaj IdempotencyKey vec obradjen, vrati stari rezultat i izadji
            var existing = await _transactionRepository.GetByIdempotencyKeyAsync(dto.IdempotencyKey);
            if (existing is not null)
                return existing.ToTransactionResponseDto();

            // otvaranje DB transakcije - sve unutar try/catch je sad "sve ili nista"
            await _unitOfWork.BeginTransactionAsync();
            try
            {
                // sortiranje Guid-ova PRE zakljucavanja - sprecava deadlock kad dva transfera
                //    idu unakrsno (uvek se zakljucava istim redosledom, bez obzira ko je source/destination)
                var firstId = dto.SourceWalletId.CompareTo(dto.DestinationWalletId) < 0
                    ? dto.SourceWalletId : dto.DestinationWalletId;
                var secondId = firstId == dto.SourceWalletId
                    ? dto.DestinationWalletId : dto.SourceWalletId;

                // zakljucavanje (FOR UPDATE) po sortiranom redosledu - ceka ako neko drugi vec drzi lock
                var firstWallet = await _walletRepository.GetByIdForUpdateAsync(firstId);
                var secondWallet = await _walletRepository.GetByIdForUpdateAsync(secondId);

                // vracanje na prava semanticka imena (source/destination), jer smo gore zakljucavali
                //    po sortiranom, ne po originalnom redosledu iz requesta
                var source = firstWallet?.Id == dto.SourceWalletId ? firstWallet : secondWallet;
                var destination = firstWallet?.Id == dto.DestinationWalletId ? firstWallet : secondWallet;

                // poslovna pravila - MORAJU biti posle lock-a, jer je tek sad balance garantovano tacan
                if (source is null) throw new WalletNotFoundException(dto.SourceWalletId);
                if (destination is null) throw new WalletNotFoundException(dto.DestinationWalletId);
                if (source.Balance < dto.Amount) throw new InsufficientFundsException(dto.SourceWalletId);

                // sama promena stanja - EF Core prati ove promene automatski (change tracking)
                source.Balance -= dto.Amount;
                destination.Balance += dto.Amount;

                // kreiranje zapisa o transakciji + upis SVEGA odjednom (oba balansa + novi red)
                var transaction = new Transaction
                {
                    SourceWalletId = source.Id,
                    DestinationWalletId = destination.Id,
                    Amount = dto.Amount,
                    Type = TransactionType.Transfer,
                    Status = TransactionStatus.Completed,
                    IdempotencyKey = dto.IdempotencyKey,
                    CompletedAt = DateTime.UtcNow
                };

                await _transactionRepository.AddAsync(transaction);
                await _transactionRepository.SaveChangesAsync();

                // sve uspesno - trajno sacuvaj i otkljucaj oba wallet-a
                await _unitOfWork.CommitAsync();
                return transaction.ToTransactionResponseDto();
            }
            catch
            {
                // bilo sta je puklo - ponisti SVE promene (nijedan balance se stvarno nije promenio) i prosledi gresku dalje
                await _unitOfWork.RollbackAsync();
                throw;
            }
        }
    }
}
