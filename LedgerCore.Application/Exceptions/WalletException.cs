namespace LedgerCore.Application.Exceptions
{
    // Bazna klasa za sve poslovne greske. GlobalExceptionHandler (Api sloj) ih mapira na HTTP status kodove,
    // tako da Application sloj ne mora da zna nista o HTTP-u.
    public abstract class DomainException : Exception
    {
        protected DomainException(string message) : base(message) { }
    }

    // 404
    public class WalletNotFoundException : DomainException
    {
        public WalletNotFoundException(Guid walletId)
            : base($"Wallet with Id {walletId} not found.") { }
    }

    // 400
    public class InvalidAmountException : DomainException
    {
        public InvalidAmountException(string message) : base(message) { }
    }

    // 400
    public class SameWalletTransferException : DomainException
    {
        public SameWalletTransferException()
            : base("Source and destination wallet must be different.") { }
    }

    // 422
    public class InsufficientFundsException : DomainException
    {
        public InsufficientFundsException(Guid walletId)
            : base($"Insufficient funds on the wallet {walletId}.") { }
    }

    // 422
    public class CurrencyMismatchException : DomainException
    {
        public CurrencyMismatchException(string sourceCurrency, string destinationCurrency)
            : base($"Cannot transfer between wallets with different currencies ({sourceCurrency} -> {destinationCurrency}).") { }
    }

    // 409 - isti IdempotencyKey je vec iskoriscen za DRUGACIJI zahtev (drugi tip, wallet ili iznos)
    public class IdempotencyConflictException : DomainException
    {
        public IdempotencyConflictException(string idempotencyKey)
            : base($"Idempotency key '{idempotencyKey}' has already been used for a different request.") { }
    }

    // 409
    public class DuplicateUserException : DomainException
    {
        public DuplicateUserException()
            : base("A user with that email or username already exists.") { }
    }

    // 409 - optimisticko zakljucavanje: neko je u medjuvremenu izmenio isti red u bazi (xmin se promenio)
    public class ConcurrencyConflictException : DomainException
    {
        public ConcurrencyConflictException()
            : base("The resource was modified by another request. Please retry.") { }
    }
}
