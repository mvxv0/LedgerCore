using LedgerCore.Application.DTOs;
using LedgerCore.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace LedgerCore.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class UsersController : ControllerBase
    {
        private readonly IUserService _userService;

        public UsersController(IUserService userService)
        {
            _userService = userService;
        }

        // duplikat email/username -> DuplicateUserException -> 409 (GlobalExceptionHandler)
        [HttpPost("register")]
        [ProducesResponseType<UserResponseDto>(StatusCodes.Status201Created)]
        [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
        public async Task<ActionResult<UserResponseDto>> Register(RegisterUserDto dto)
        {
            var result = await _userService.RegisterAsync(dto);
            return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
        }

        [HttpGet("{id:guid}")]
        [ProducesResponseType<UserResponseDto>(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<UserResponseDto>> GetById(Guid id)
        {
            var user = await _userService.GetByIdAsync(id);
            if (user is null) return NotFound();

            return Ok(user);
        }

        // samo za testiranje - u nivou 3 (JWT) ovo postaje endpoint samo za administratora
        [HttpGet]
        public async Task<ActionResult<IEnumerable<UserResponseDto>>> GetAll()
        {
            var users = await _userService.GetAllAsync();
            return Ok(users);
        }
    }
}
