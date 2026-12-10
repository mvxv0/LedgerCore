using LedgerCore.Application.DTOs;
using LedgerCore.Application.Exceptions;
using LedgerCore.Application.Interfaces;
using LedgerCore.Application.Mappers;
using LedgerCore.Domain.Entities;
using LedgerCore.Domain.Enums;

namespace LedgerCore.Application.Services
{
    public class WalletService : IWalletService
    {
        // ime UNIQUE indeksa na Transactions.IdempotencyKey (generise ga EF: IX_<Tabela>_<Kolona>)
        private const string IdempotencyKeyIndex = "IX_Transactions_IdempotencyKey";

        // broj pokusaja kod optimistickog zakljucavanja pre nego sto klijentu vratimo 409 Conflict
        private const int MaxConcurrencyRetries = 3;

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

        public async Task<PagedResultDto<TransactionResponseDto>> GetTransactionsAsync(Guid walletId, TransactionFilterDto filter)
        {
            // za nepostojeci wallet vracamo 404, ne praznu listu
            var wallet = await _walletRepository.GetByIdAsync(walletId);
            if (wallet is null)
                throw new WalletNotFoundException(walletId);

            var (items, totalCount) = await _transactionRepository.GetPagedByWalletIdAsync(walletId, filter);

            return new PagedResultDto<TransactionResponseDto>
            {
                Items = items.Select(t => t.ToTransactionResponseDto()).ToList(),
                Page = filter.Page,
                PageSize = filter.PageSize,
                TotalCount = totalCount
            };
        }

        // deposit - koristi OPTIMISTICKO zakljucavanje (PostgreSQL xmin + retry), za razliku od
        // Withdraw/Transfer koji koriste PESIMISTICKO (SELECT ... FOR UPDATE).
        // Nema zakljucavanja reda pri citanju; ako neko u medjuvremenu izmeni wallet, SaveChanges baca
        // ConcurrencyConflictException pa ponovo ucitavamo najsvezije stanje i pokusavamo opet (do 3 puta).
        public async Task<TransactionResponseDto> DepositAsync(DepositDto dto)
        {
            ValidateAmount(dto.Amount);

            for (var attempt = 1; attempt <= MaxConcurrencyRetries; attempt++)
            {
                var processed = await FindProcessedAsync(dto.IdempotencyKey, TransactionType.Deposit, null, dto.WalletId, dto.Amount);
                if (processed is not null)
                    return processed;

                // tracked ucitavanje bez FOR UPDATE - EF pamti pocetnu vrednost xmin-a
                var wallet = await _walletRepository.GetByIdTrackedAsync(dto.WalletId)
                    ?? throw new WalletNotFoundException(dto.WalletId);

                wallet.Balance += dto.Amount;

                var transaction = new Transaction
                {
                    DestinationWalletId = wallet.Id,
                    Amount = dto.Amount,
                    Type = TransactionType.Deposit,
                    Status = TransactionStatus.Completed,
                    IdempotencyKey = dto.IdempotencyKey,
                    CompletedAt = DateTime.UtcNow
                };

                await _transactionRepository.AddAsync(transaction);

                try
                {
                    // jedan SaveChangesAsync = jedna DB transakcija (UPDATE Wallets ... WHERE xmin = @v + INSERT Transactions)
                    await _unitOfWork.SaveChangesAsync();
                    return transaction.ToTransactionResponseDto();
                }
                catch (ConcurrencyConflictException) when (attempt < MaxConcurrencyRetries)
                {
                    // cistimo zastarele entitete iz EF memorije i pokusavamo ponovo sa svezim Balance/xmin
                    _unitOfWork.ClearChangeTracker();
                }
                catch (UniqueConstraintViolationException ex) when (ex.ConstraintName == IdempotencyKeyIndex)
                {
                    // dva istovremena zahteva sa istim IdempotencyKey su prosla prvu proveru:
                    // ako je zahtev identican, vracamo vec sacuvan rezultat; ako je drugaciji, baca 409
                    _unitOfWork.ClearChangeTracker();
                    var existing = await FindProcessedAsync(dto.IdempotencyKey, TransactionType.Deposit, null, dto.WalletId, dto.Amount);
                    if (existing is not null)
                        return existing;

                    throw new IdempotencyConflictException(dto.IdempotencyKey);
                }
            }

            // unreachable zbog uslova "when (attempt < MaxConcurrencyRetries)", ali kompajler trazi return/throw
            throw new ConcurrencyConflictException();
        }

        //withdraw
        public async Task<TransactionResponseDto> WithdrawAsync(WithdrawDto dto)
        {
            ValidateAmount(dto.Amount);

            return await ExecuteInTransactionAsync(dto.IdempotencyKey, async () =>
            {
                // bez lock-a: stanje 1000, dve istovremene isplate po 1000 -> obe procitaju 1000,
                // obe prodju proveru i korisnik podigne 2000 (double spend)
                var wallet = await _walletRepository.GetByIdForUpdateAsync(dto.WalletId)
                    ?? throw new WalletNotFoundException(dto.WalletId);

                var processed = await FindProcessedAsync(dto.IdempotencyKey, TransactionType.Withdraw, wallet.Id, null, dto.Amount);
                if (processed is not null)
                    return processed;

                // poslovno pravilo - posle lock-a, jer je tek sad Balance garantovano tacan
                if (wallet.Balance < dto.Amount)
                    throw new InsufficientFundsException(dto.WalletId);

                wallet.Balance -= dto.Amount;

                var transaction = new Transaction
                {
                    SourceWalletId = wallet.Id,
                    Amount = dto.Amount,
                    Type = TransactionType.Withdraw,
                    Status = TransactionStatus.Completed,
                    IdempotencyKey = dto.IdempotencyKey,
                    CompletedAt = DateTime.UtcNow
                };

                await _transactionRepository.AddAsync(transaction);
                await _unitOfWork.SaveChangesAsync();

                return transaction.ToTransactionResponseDto();
            });
        }

        //transfer
        public async Task<TransactionResponseDto> TransferAsync(TransferDto dto)
        {
            // osnovna validacija ulaza (ne dira bazu, radi se prva)
            ValidateAmount(dto.Amount);

            if (dto.SourceWalletId == dto.DestinationWalletId)
                throw new SameWalletTransferException();

            return await ExecuteInTransactionAsync(dto.IdempotencyKey, async () =>
            {
                // sortiranje Guid-ova PRE zakljucavanja - sprecava deadlock kad dva transfera
                // idu unakrsno (uvek se zakljucava istim redosledom, bez obzira ko je source/destination)
                var firstId = dto.SourceWalletId.CompareTo(dto.DestinationWalletId) < 0
                    ? dto.SourceWalletId : dto.DestinationWalletId;
                var secondId = firstId == dto.SourceWalletId
                    ? dto.DestinationWalletId : dto.SourceWalletId;

                // zakljucavanje (FOR UPDATE) po sortiranom redosledu - ceka ako neko drugi vec drzi lock
                var firstWallet = await _walletRepository.GetByIdForUpdateAsync(firstId);
                var secondWallet = await _walletRepository.GetByIdForUpdateAsync(secondId);

                // vracanje na prava semanticka imena (source/destination)
                var source = firstWallet?.Id == dto.SourceWalletId ? firstWallet : secondWallet;
                var destination = firstWallet?.Id == dto.DestinationWalletId ? firstWallet : secondWallet;

                if (source is null) throw new WalletNotFoundException(dto.SourceWalletId);
                if (destination is null) throw new WalletNotFoundException(dto.DestinationWalletId);

                // idempotentnost - posle lock-a (isti razlog kao kod deposit-a)
                var processed = await FindProcessedAsync(dto.IdempotencyKey, TransactionType.Transfer, source.Id, destination.Id, dto.Amount);
                if (processed is not null)
                    return processed;

                // poslovna pravila - MORAJU biti posle lock-a
                if (source.Currency != destination.Currency)
                    throw new CurrencyMismatchException(source.Currency, destination.Currency);

                if (source.Balance < dto.Amount)
                    throw new InsufficientFundsException(dto.SourceWalletId);

                source.Balance -= dto.Amount;
                destination.Balance += dto.Amount;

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
                await _unitOfWork.SaveChangesAsync();

                return transaction.ToTransactionResponseDto();
            });
        }

        // ---------------------------------------------------------------------------------------------

        // Zajednicki "sve ili nista" obrazac za sve operacije nad novcem:
        // otvori transakciju -> izvrsi operaciju -> commit; bilo kakva greska -> rollback.
        private async Task<TransactionResponseDto> ExecuteInTransactionAsync(
            string idempotencyKey, Func<Task<TransactionResponseDto>> operation)
        {
            await _unitOfWork.BeginTransactionAsync();
            try
            {
                var result = await operation();

                // tek ovde se oslobadjaju lock-ovi i promene postaju vidljive drugima
                await _unitOfWork.CommitAsync();
                return result;
            }
            catch (UniqueConstraintViolationException ex) when (ex.ConstraintName == IdempotencyKeyIndex)
            {
                // isti kljuc je istovremeno iskoriscen za zahtev nad DRUGIM wallet-om (inace bi cekao na lock
                // i bio uhvacen u FindProcessedAsync) - to je drugaciji zahtev, pa je konflikt
                await _unitOfWork.RollbackAsync();
                throw new IdempotencyConflictException(idempotencyKey);
            }
            catch
            {
                // bilo sta je puklo - ponisti SVE promene i prosledi gresku dalje
                await _unitOfWork.RollbackAsync();
                throw;
            }
        }

        // Vraca rezultat ako je zahtev sa ovim kljucem vec obradjen.
        // Ako je kljuc iskoriscen za DRUGACIJI zahtev (drugi tip, wallet ili iznos) - baca konflikt,
        // umesto da tiho vrati rezultat neke druge operacije.
        private async Task<TransactionResponseDto?> FindProcessedAsync(
            string idempotencyKey, TransactionType type, Guid? sourceWalletId, Guid? destinationWalletId, decimal amount)
        {
            var existing = await _transactionRepository.GetByIdempotencyKeyAsync(idempotencyKey);
            if (existing is null)
                return null;

            var isSameRequest = existing.Type == type
                && existing.SourceWalletId == sourceWalletId
                && existing.DestinationWalletId == destinationWalletId
                && existing.Amount == amount;

            if (!isSameRequest)
                throw new IdempotencyConflictException(idempotencyKey);

            return existing.ToTransactionResponseDto();
        }

        // DTO validacija vec hvata ove slucajeve na ulazu u API, ali servis ne sme da se oslanja na to
        // (moze ga pozvati i pozadinski posao, test...)
        private static void ValidateAmount(decimal amount)
        {
            if (amount <= 0)
                throw new InvalidAmountException("Amount must be greater than zero.");

            if (decimal.Round(amount, 2) != amount)
                throw new InvalidAmountException("Amount can have at most two decimal places.");
        }
    }
}
