using LedgerCore.Application.DTOs;
using LedgerCore.Application.Exceptions;
using LedgerCore.Application.Interfaces;
using LedgerCore.Application.Mappers;
using LedgerCore.Domain.Entities;

namespace LedgerCore.Application.Services
{
    public class UserService : IUserService
    {
        private const string DefaultCurrency = "RSD";

        private readonly IUserRepository _userRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IPasswordHasher _passwordHasher;

        public UserService(IUserRepository userRepository, IUnitOfWork unitOfWork, IPasswordHasher passwordHasher)
        {
            _userRepository = userRepository;
            _unitOfWork = unitOfWork;
            _passwordHasher = passwordHasher;
        }

        public async Task<UserResponseDto> RegisterAsync(RegisterUserDto dto)
        {
            var email = dto.Email.Trim().ToLowerInvariant();
            var username = dto.Username.Trim();

            // brza provera radi lepse poruke - ali NIJE dovoljna sama po sebi:
            // dva istovremena zahteva mogu oba proci ovu proveru (check-then-act race condition)
            if (await _userRepository.ExistsAsync(email, username))
                throw new DuplicateUserException();

            var user = dto.ToUser(_passwordHasher.Hash(dto.Password));

            // wallet se dodaje kroz navigaciju, pa EF upisuje i korisnika i wallet
            // u JEDNOM SaveChanges pozivu = jednoj DB transakciji (ili oba, ili nijedan)
            user.Wallets.Add(new Wallet
            {
                Balance = 0m,
                Currency = DefaultCurrency
            });

            await _userRepository.AddAsync(user);

            try
            {
                await _unitOfWork.SaveChangesAsync();
            }
            catch (UniqueConstraintViolationException)
            {
                // pravu zastitu od duplikata daje UNIQUE indeks u bazi - ovde hvatamo "pobednika" trke
                throw new DuplicateUserException();
            }

            return user.ToUserResponseDto();
        }

        public async Task<UserResponseDto?> GetByIdAsync(Guid id)
        {
            var user = await _userRepository.GetByIdAsync(id);
            return user?.ToUserResponseDto();
        }

        public async Task<IEnumerable<UserResponseDto>> GetAllAsync()
        {
            var users = await _userRepository.GetAllAsync();
            return users.Select(u => u.ToUserResponseDto());
        }
    }
}
