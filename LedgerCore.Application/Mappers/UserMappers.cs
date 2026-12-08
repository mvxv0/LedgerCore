using LedgerCore.Application.DTOs;
using LedgerCore.Domain.Entities;

namespace LedgerCore.Application.Mappers
{
    public static class UserMappers
    {
        // server ka klijentu
        public static UserResponseDto ToUserResponseDto(this User user)
        {
            return new UserResponseDto
            {
                Id = user.Id,
                Username = user.Username,
                Email = user.Email,
                CreatedAt = user.CreatedAt
            };
        }

        // klijent ka serveru - mapper samo prepisuje podatke, hesiranje lozinke je posao servisa
        public static User ToUser(this RegisterUserDto dto, string passwordHash)
        {
            return new User
            {
                Username = dto.Username.Trim(),
                Email = dto.Email.Trim().ToLowerInvariant(),
                PasswordHash = passwordHash
            };
        }
    }
}
