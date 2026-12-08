using System.ComponentModel.DataAnnotations;

namespace LedgerCore.Application.DTOs
{
    public class RegisterUserDto
    {
        [Required]
        [StringLength(50, MinimumLength = 3)]
        [RegularExpression(@"^[a-zA-Z0-9._-]+$", ErrorMessage = "Username can contain only letters, digits, '.', '_' and '-'.")]
        public string Username { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [StringLength(256)]
        public string Email { get; set; } = string.Empty;

        // jaka lozinka: min 8 karaktera, bar jedno malo slovo, jedno veliko slovo i jedna cifra
        [Required]
        [StringLength(128, MinimumLength = 8)]
        [RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).+$",
            ErrorMessage = "Password must contain at least one lowercase letter, one uppercase letter and one digit.")]
        public string Password { get; set; } = string.Empty;
    }
}
