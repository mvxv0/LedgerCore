using LedgerCore.Application.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace LedgerCore.Api.Middleware
{
    // Jedno mesto koje pretvara izuzetke u HTTP odgovore (ProblemDetails, RFC 9457),
    // umesto try/catch blokova u svakom kontroleru.
    public sealed class GlobalExceptionHandler : IExceptionHandler
    {
        private readonly IProblemDetailsService _problemDetailsService;
        private readonly ILogger<GlobalExceptionHandler> _logger;

        public GlobalExceptionHandler(IProblemDetailsService problemDetailsService, ILogger<GlobalExceptionHandler> logger)
        {
            _problemDetailsService = problemDetailsService;
            _logger = logger;
        }

        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            var (status, title) = exception switch
            {
                WalletNotFoundException => (StatusCodes.Status404NotFound, "Resource not found"),
                InvalidAmountException or SameWalletTransferException => (StatusCodes.Status400BadRequest, "Invalid request"),
                InsufficientFundsException or CurrencyMismatchException => (StatusCodes.Status422UnprocessableEntity, "Business rule violation"),
                IdempotencyConflictException or DuplicateUserException or ConcurrencyConflictException
                    => (StatusCodes.Status409Conflict, "Conflict"),
                _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred")
            };

            if (status == StatusCodes.Status500InternalServerError)
                _logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
            else
                _logger.LogInformation("Request rejected ({Status}): {Message}", status, exception.Message);

            httpContext.Response.StatusCode = status;

            return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                Exception = exception,
                ProblemDetails = new ProblemDetails
                {
                    Status = status,
                    Title = title,
                    // poruku poslovne greske vracamo klijentu, ali za 500 NIKADA ne vracamo detalje (stack trace, SQL...)
                    Detail = exception is DomainException ? exception.Message : null
                }
            });
        }
    }
}
