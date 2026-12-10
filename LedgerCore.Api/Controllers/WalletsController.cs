using LedgerCore.Application.DTOs;
using LedgerCore.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace LedgerCore.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class WalletsController : ControllerBase
    {
        private readonly IWalletService _walletService;

        public WalletsController(IWalletService walletService)
        {
            _walletService = walletService;
        }

        [HttpGet("{id:guid}")]
        [ProducesResponseType<WalletResponseDto>(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<WalletResponseDto>> GetById(Guid id)
        {
            var wallet = await _walletService.GetByIdAsync(id);
            if (wallet is null) return NotFound();

            return Ok(wallet);
        }

        [HttpGet("user/{userId:guid}")]
        public async Task<ActionResult<IEnumerable<WalletResponseDto>>> GetByUserId(Guid userId)
        {
            var wallets = await _walletService.GetByUserIdAsync(userId);
            return Ok(wallets);
        }

        [HttpGet("{id:guid}/transactions")]
        [ProducesResponseType<PagedResultDto<TransactionResponseDto>>(StatusCodes.Status200OK)]
        [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<PagedResultDto<TransactionResponseDto>>> GetTransactions(
            Guid id, [FromQuery] TransactionFilterDto filter)
        {
            return Ok(await _walletService.GetTransactionsAsync(id, filter));
        }

        // greske (404, 422, 409...) obradjuje GlobalExceptionHandler, a neispravan DTO (400) [ApiController]

        [HttpPost("deposit")]
        [ProducesResponseType<TransactionResponseDto>(StatusCodes.Status200OK)]
        [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
        public async Task<ActionResult<TransactionResponseDto>> Deposit(DepositDto dto)
        {
            return Ok(await _walletService.DepositAsync(dto));
        }

        [HttpPost("withdraw")]
        [ProducesResponseType<TransactionResponseDto>(StatusCodes.Status200OK)]
        [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
        public async Task<ActionResult<TransactionResponseDto>> Withdraw(WithdrawDto dto)
        {
            return Ok(await _walletService.WithdrawAsync(dto));
        }

        [HttpPost("transfer")]
        [ProducesResponseType<TransactionResponseDto>(StatusCodes.Status200OK)]
        [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
        public async Task<ActionResult<TransactionResponseDto>> Transfer(TransferDto dto)
        {
            return Ok(await _walletService.TransferAsync(dto));
        }
    }
}
