using LedgerCore.Application.DTOs;
using LedgerCore.Application.Exceptions;
using LedgerCore.Application.Interfaces;
using LedgerCore.Application.Services;
using LedgerCore.Domain.Entities;
using Moq;

namespace LedgerCore.Tests.Unit
{
    public class UserServiceUnitTests
    {
        private readonly Mock<IUserRepository> _userRepo = new();
        private readonly Mock<IUnitOfWork> _uow = new();
        private readonly Mock<IPasswordHasher> _hasher = new();
        private readonly UserService _sut;

        public UserServiceUnitTests()
        {
            _sut = new UserService(_userRepo.Object, _uow.Object, _hasher.Object);
        }

        [Fact]
        public async Task Register_ValidUser_CreatesUserAndDefaultRsdWalletInSingleSave()
        {
            User? capturedUser = null;
            _userRepo.Setup(r => r.ExistsAsync("pera@example.com", "pera")).ReturnsAsync(false);
            _hasher.Setup(h => h.Hash("Lozinka123")).Returns("hashed_pw");
            _userRepo.Setup(r => r.AddAsync(It.IsAny<User>()))
                .Callback<User>(u => capturedUser = u)
                .Returns(Task.CompletedTask);

            var result = await _sut.RegisterAsync(new RegisterUserDto
            {
                Username = " pera ",
                Email = " Pera@Example.com ",
                Password = "Lozinka123"
            });

            Assert.Equal("pera", result.Username);
            Assert.Equal("pera@example.com", result.Email);
            Assert.NotNull(capturedUser);
            Assert.Equal("hashed_pw", capturedUser!.PasswordHash);
            Assert.Single(capturedUser.Wallets);
            Assert.Equal("RSD", capturedUser.Wallets.First().Currency);
            Assert.Equal(0m, capturedUser.Wallets.First().Balance);

            // atomicnost: samo JEDAN SaveChanges poziv za korisnika i novcanik
            _uow.Verify(u => u.SaveChangesAsync(), Times.Once);
        }

        [Fact]
        public async Task Register_DuplicateUser_ThrowsDuplicateUserException()
        {
            _userRepo.Setup(r => r.ExistsAsync("pera@example.com", "pera")).ReturnsAsync(true);

            await Assert.ThrowsAsync<DuplicateUserException>(() => _sut.RegisterAsync(new RegisterUserDto
            {
                Username = "pera",
                Email = "pera@example.com",
                Password = "Lozinka123"
            }));

            _uow.Verify(u => u.SaveChangesAsync(), Times.Never);
        }
    }
}
