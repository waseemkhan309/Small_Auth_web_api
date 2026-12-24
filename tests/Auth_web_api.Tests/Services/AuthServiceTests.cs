using Auth_web_api.DTOs;
using Auth_web_api.Exception;
using Auth_web_api.Models;
using Auth_web_api.Options;
using Auth_web_api.Repositories.Interfaces;
using Auth_web_api.Services.Implementations;
using Auth_web_api.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Moq;

namespace Auth_web_api.Tests.Services
{
    public class AuthServiceTests
    {
        private readonly Mock<IUserRepository> _userRepository = new();
        private readonly Mock<IRoleRepository> _roleRepository = new();
        private readonly Mock<IRefreshTokenRepository> _refreshTokenRepository = new();
        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly PasswordHasher<User> _passwordHasher = new();
        private readonly Mock<ITokenService> _tokenService = new();
        private readonly JwtOptions _jwtOptions;
        private readonly AuthService _authService;

        public AuthServiceTests()
        {
            _jwtOptions = new JwtOptions
            {
                Key = "test-signing-key-that-is-at-least-thirty-two-characters-long",
                AccessTokenMinutes = 15,
                RefreshTokenDays = 7,
                MaxFailedLoginAttempts = 5,
                LockoutMinutes = 15
            };

            _unitOfWork
                .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(1);

            _authService = new AuthService(
                _userRepository.Object,
                _roleRepository.Object,
                _refreshTokenRepository.Object,
                _unitOfWork.Object,
                _passwordHasher,
                _tokenService.Object,
                Microsoft.Extensions.Options.Options.Create(_jwtOptions));
        }

        // ---------- Register ----------

        [Fact]
        public async Task RegisterAsync_WhenEmailIsNew_CreatesUserAndAssignsDefaultRole()
        {
            _userRepository
                .Setup(r => r.ExistsByEmailAsync("jane@example.com", It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            Role? addedRole = null;
            _roleRepository
                .Setup(r => r.GetByNameAsync("User", It.IsAny<CancellationToken>()))
                .ReturnsAsync((Role?)null);
            _roleRepository
                .Setup(r => r.AddAsync(It.IsAny<Role>(), It.IsAny<CancellationToken>()))
                .Callback<Role, CancellationToken>((role, _) => addedRole = role)
                .Returns(Task.CompletedTask);

            User? addedUser = null;
            _userRepository
                .Setup(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
                .Callback<User, CancellationToken>((user, _) => addedUser = user)
                .Returns(Task.CompletedTask);

            var request = new RegisterRequest
            {
                FullName = "  Jane Doe  ",
                Email = "  Jane@Example.com  ",
                Password = "Password123!"
            };

            var response = await _authService.RegisterAsync(request);

            Assert.NotNull(addedRole);
            Assert.Equal("User", addedRole!.Name);
            Assert.NotNull(addedUser);
            Assert.Equal("Jane Doe", addedUser!.FullName);
            Assert.Equal("jane@example.com", addedUser.Email);
            Assert.NotEqual("Password123!", addedUser.PasswordHash);
            Assert.True(addedUser.IsActive);
            Assert.False(addedUser.IsEmailConfirmed);
            Assert.Single(addedUser.UserRoles);
            Assert.Same(addedRole, addedUser.UserRoles.First().Role);
            Assert.Equal(
                PasswordVerificationResult.Success,
                _passwordHasher.VerifyHashedPassword(addedUser, addedUser.PasswordHash, "Password123!"));

            Assert.Equal(addedUser.Id, response.Id);
            Assert.Equal("jane@example.com", response.Email);
            Assert.Equal("Jane Doe", response.FullName);
            _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RegisterAsync_WhenDefaultRoleExists_DoesNotCreateRoleAgain()
        {
            var existingRole = new Role { Name = "User" };

            _userRepository
                .Setup(r => r.ExistsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            _roleRepository
                .Setup(r => r.GetByNameAsync("User", It.IsAny<CancellationToken>()))
                .ReturnsAsync(existingRole);
            _userRepository
                .Setup(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await _authService.RegisterAsync(new RegisterRequest
            {
                FullName = "Jane Doe",
                Email = "jane@example.com",
                Password = "Password123!"
            });

            _roleRepository.Verify(
                r => r.AddAsync(It.IsAny<Role>(), It.IsAny<CancellationToken>()),
                Times.Never);
            _userRepository.Verify(
                r => r.AddAsync(
                    It.Is<User>(u => u.UserRoles.Count == 1 && u.UserRoles.First().Role == existingRole),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task RegisterAsync_WhenEmailAlreadyExists_ThrowsConflictException()
        {
            _userRepository
                .Setup(r => r.ExistsByEmailAsync("jane@example.com", It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            await Assert.ThrowsAsync<ConflictException>(() => _authService.RegisterAsync(
                new RegisterRequest
                {
                    FullName = "Jane Doe",
                    Email = "JANE@example.com",
                    Password = "Password123!"
                }));

            _userRepository.Verify(
                r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
                Times.Never);
            _unitOfWork.Verify(
                u => u.SaveChangesAsync(It.IsAny<CancellationToken>()),
                Times.Never);
        }

        // ---------- Login ----------

        [Fact]
        public async Task LoginAsync_WhenCredentialsAreValid_ReturnsTokensAndResetsLockoutState()
        {
            var user = CreateUser("Password123!");
            user.FailedLoginCount = 2;
            user.LockoutEndsAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            SetupTokenGeneration(user);

            _userRepository
                .Setup(r => r.GetByEmailAsync("jane@example.com", It.IsAny<CancellationToken>()))
                .ReturnsAsync(user);

            RefreshToken? addedToken = null;
            _refreshTokenRepository
                .Setup(r => r.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
                .Callback<RefreshToken, CancellationToken>((token, _) => addedToken = token)
                .Returns(Task.CompletedTask);

            var response = await _authService.LoginAsync(new LoginRequest
            {
                Email = " JANE@Example.com ",
                Password = "Password123!"
            });

            Assert.Equal("access-token", response.AccessToken);
            Assert.Equal("new-refresh-token", response.RefreshToken);
            Assert.Equal(user.Id, response.User.Id);
            Assert.Equal(0, user.FailedLoginCount);
            Assert.Null(user.LockoutEndsAt);
            Assert.NotNull(addedToken);
            Assert.Equal(user.Id, addedToken!.UserId);
            Assert.Equal("hash-new-refresh-token", addedToken.TokenHash);
            Assert.True(addedToken.ExpiresAt > DateTimeOffset.UtcNow);
            Assert.Null(addedToken.RevokedAt);
            _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task LoginAsync_WhenPasswordIsWrong_IncrementsFailedLoginCountAndThrowsUnauthorized()
        {
            var user = CreateUser("Password123!");
            SetupTokenGeneration(user);

            _userRepository
                .Setup(r => r.GetByEmailAsync("jane@example.com", It.IsAny<CancellationToken>()))
                .ReturnsAsync(user);

            await Assert.ThrowsAsync<UnauthorizedException>(() => _authService.LoginAsync(
                new LoginRequest { Email = "jane@example.com", Password = "WrongPassword!" }));

            Assert.Equal(1, user.FailedLoginCount);
            Assert.Null(user.LockoutEndsAt);
            Assert.NotNull(user.UpdatedAt);
            _userRepository.Verify(r => r.Update(user), Times.Once);
            _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
            _refreshTokenRepository.Verify(
                r => r.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task LoginAsync_WhenFailedAttemptsReachLimit_LocksAccount()
        {
            var user = CreateUser("Password123!");
            user.FailedLoginCount = _jwtOptions.MaxFailedLoginAttempts - 1;

            _userRepository
                .Setup(r => r.GetByEmailAsync("jane@example.com", It.IsAny<CancellationToken>()))
                .ReturnsAsync(user);

            await Assert.ThrowsAsync<UnauthorizedException>(() => _authService.LoginAsync(
                new LoginRequest { Email = "jane@example.com", Password = "WrongPassword!" }));

            Assert.Equal(0, user.FailedLoginCount);
            Assert.NotNull(user.LockoutEndsAt);
            Assert.InRange(
                user.LockoutEndsAt!.Value,
                DateTimeOffset.UtcNow.AddMinutes(_jwtOptions.LockoutMinutes - 1),
                DateTimeOffset.UtcNow.AddMinutes(_jwtOptions.LockoutMinutes + 1));
            _userRepository.Verify(r => r.Update(user), Times.Once);
        }

        [Fact]
        public async Task LoginAsync_WhenAccountIsLocked_ThrowsUnauthorizedWithoutUpdating()
        {
            var user = CreateUser("Password123!");
            user.LockoutEndsAt = DateTimeOffset.UtcNow.AddMinutes(10);

            _userRepository
                .Setup(r => r.GetByEmailAsync("jane@example.com", It.IsAny<CancellationToken>()))
                .ReturnsAsync(user);

            await Assert.ThrowsAsync<UnauthorizedException>(() => _authService.LoginAsync(
                new LoginRequest { Email = "jane@example.com", Password = "Password123!" }));

            _userRepository.Verify(r => r.Update(It.IsAny<User>()), Times.Never);
            _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task LoginAsync_WhenEmailDoesNotExist_ThrowsUnauthorized()
        {
            _userRepository
                .Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((User?)null);

            await Assert.ThrowsAsync<UnauthorizedException>(() => _authService.LoginAsync(
                new LoginRequest { Email = "missing@example.com", Password = "Password123!" }));

            _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task LoginAsync_WhenAccountIsInactive_ThrowsForbidden()
        {
            var user = CreateUser("Password123!", isActive: false);

            _userRepository
                .Setup(r => r.GetByEmailAsync("jane@example.com", It.IsAny<CancellationToken>()))
                .ReturnsAsync(user);

            await Assert.ThrowsAsync<ForbiddenException>(() => _authService.LoginAsync(
                new LoginRequest { Email = "jane@example.com", Password = "Password123!" }));
        }

        // ---------- Refresh ----------

        [Fact]
        public async Task RefreshTokenAsync_WhenTokenIsValid_RotatesTokens()
        {
            var user = CreateUser("Password123!");
            SetupTokenGeneration(user);
            _tokenService
                .Setup(t => t.HashRefreshToken("old-refresh-token"))
                .Returns("hash-old-refresh-token");

            var storedToken = new RefreshToken
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                TokenHash = "hash-old-refresh-token",
                User = user,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-1),
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(6)
            };

            _refreshTokenRepository
                .Setup(r => r.GetByTokenHashAsync("hash-old-refresh-token", It.IsAny<CancellationToken>()))
                .ReturnsAsync(storedToken);

            RefreshToken? addedToken = null;
            _refreshTokenRepository
                .Setup(r => r.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
                .Callback<RefreshToken, CancellationToken>((token, _) => addedToken = token)
                .Returns(Task.CompletedTask);

            var response = await _authService.RefreshTokenAsync(
                new RefreshTokenRequest { RefreshToken = "old-refresh-token" });

            Assert.NotNull(response);
            Assert.Equal("access-token", response.AccessToken);
            Assert.Equal("new-refresh-token", response.RefreshToken);
            Assert.NotNull(storedToken.RevokedAt);
            _refreshTokenRepository.Verify(r => r.Update(storedToken), Times.Once);
            Assert.NotNull(addedToken);
            Assert.Equal("hash-new-refresh-token", addedToken!.TokenHash);
            _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RefreshTokenAsync_WhenTokenIsUnknown_ThrowsUnauthorized()
        {
            _tokenService.Setup(t => t.HashRefreshToken("unknown")).Returns("hash-unknown");
            _refreshTokenRepository
                .Setup(r => r.GetByTokenHashAsync("hash-unknown", It.IsAny<CancellationToken>()))
                .ReturnsAsync((RefreshToken?)null);

            await Assert.ThrowsAsync<UnauthorizedException>(() => _authService.RefreshTokenAsync(
                new RefreshTokenRequest { RefreshToken = "unknown" }));
        }

        [Fact]
        public async Task RefreshTokenAsync_WhenTokenIsRevoked_ThrowsUnauthorized()
        {
            var storedToken = CreateStoredToken();
            storedToken.RevokedAt = DateTimeOffset.UtcNow.AddMinutes(-5);
            SetupStoredToken(storedToken);

            await Assert.ThrowsAsync<UnauthorizedException>(() => _authService.RefreshTokenAsync(
                new RefreshTokenRequest { RefreshToken = "old-refresh-token" }));

            _refreshTokenRepository.Verify(r => r.Update(It.IsAny<RefreshToken>()), Times.Never);
            _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task RefreshTokenAsync_WhenTokenIsExpired_ThrowsUnauthorized()
        {
            var storedToken = CreateStoredToken();
            storedToken.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            SetupStoredToken(storedToken);

            await Assert.ThrowsAsync<UnauthorizedException>(() => _authService.RefreshTokenAsync(
                new RefreshTokenRequest { RefreshToken = "old-refresh-token" }));
        }

        [Fact]
        public async Task RefreshTokenAsync_WhenUserIsInactive_ThrowsUnauthorized()
        {
            var user = CreateUser("Password123!", isActive: false);
            var storedToken = CreateStoredToken();
            storedToken.User = user;
            SetupStoredToken(storedToken);

            await Assert.ThrowsAsync<UnauthorizedException>(() => _authService.RefreshTokenAsync(
                new RefreshTokenRequest { RefreshToken = "old-refresh-token" }));
        }

        [Fact]
        public async Task RefreshTokenAsync_WhenTokenIsBlank_ThrowsBadRequest()
        {
            await Assert.ThrowsAsync<BadRequestException>(() => _authService.RefreshTokenAsync(
                new RefreshTokenRequest { RefreshToken = "   " }));

            _refreshTokenRepository.Verify(
                r => r.GetByTokenHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        // ---------- Revoke ----------

        [Fact]
        public async Task RevokeTokenAsync_WhenTokenIsActive_RevokesAndSaves()
        {
            var storedToken = CreateStoredToken();
            SetupStoredToken(storedToken);

            await _authService.RevokeTokenAsync(
                new RefreshTokenRequest { RefreshToken = "old-refresh-token" });

            Assert.NotNull(storedToken.RevokedAt);
            _refreshTokenRepository.Verify(r => r.Update(storedToken), Times.Once);
            _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RevokeTokenAsync_WhenTokenIsAlreadyRevoked_DoesNothing()
        {
            var storedToken = CreateStoredToken();
            var revokedAt = DateTimeOffset.UtcNow.AddMinutes(-5);
            storedToken.RevokedAt = revokedAt;
            SetupStoredToken(storedToken);

            await _authService.RevokeTokenAsync(
                new RefreshTokenRequest { RefreshToken = "old-refresh-token" });

            Assert.Equal(revokedAt, storedToken.RevokedAt);
            _refreshTokenRepository.Verify(r => r.Update(It.IsAny<RefreshToken>()), Times.Never);
            _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task RevokeTokenAsync_WhenTokenIsUnknown_DoesNothing()
        {
            _tokenService.Setup(t => t.HashRefreshToken("unknown")).Returns("hash-unknown");
            _refreshTokenRepository
                .Setup(r => r.GetByTokenHashAsync("hash-unknown", It.IsAny<CancellationToken>()))
                .ReturnsAsync((RefreshToken?)null);

            await _authService.RevokeTokenAsync(
                new RefreshTokenRequest { RefreshToken = "unknown" });

            _refreshTokenRepository.Verify(r => r.Update(It.IsAny<RefreshToken>()), Times.Never);
            _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task RevokeTokenAsync_WhenTokenIsBlank_ThrowsBadRequest()
        {
            await Assert.ThrowsAsync<BadRequestException>(() => _authService.RevokeTokenAsync(
                new RefreshTokenRequest { RefreshToken = string.Empty }));
        }

        // ---------- Helpers ----------

        private User CreateUser(string password, bool isActive = true)
        {
            var user = new User
            {
                Id = Guid.NewGuid(),
                FullName = "Jane Doe",
                Email = "jane@example.com",
                IsActive = isActive,
                CreatedAt = DateTimeOffset.UtcNow
            };
            user.PasswordHash = _passwordHasher.HashPassword(user, password);

            var role = new Role { Name = "User" };
            user.UserRoles.Add(new UserRole
            {
                UserId = user.Id,
                RoleId = role.Id,
                User = user,
                Role = role
            });

            return user;
        }

        private void SetupTokenGeneration(User user)
        {
            _tokenService
                .Setup(t => t.GenerateAccessToken(user))
                .Returns(("access-token", DateTimeOffset.UtcNow.AddMinutes(15)));
            _tokenService
                .Setup(t => t.GenerateRefreshToken())
                .Returns(("new-refresh-token", DateTimeOffset.UtcNow.AddDays(7)));
            _tokenService
                .Setup(t => t.HashRefreshToken(It.IsAny<string>()))
                .Returns<string>(token => "hash-" + token);
        }

        private RefreshToken CreateStoredToken()
        {
            return new RefreshToken
            {
                Id = Guid.NewGuid(),
                UserId = Guid.NewGuid(),
                TokenHash = "hash-old-refresh-token",
                User = CreateUser("Password123!"),
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-1),
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(6)
            };
        }

        private void SetupStoredToken(RefreshToken storedToken)
        {
            _tokenService
                .Setup(t => t.HashRefreshToken("old-refresh-token"))
                .Returns("hash-old-refresh-token");
            _refreshTokenRepository
                .Setup(r => r.GetByTokenHashAsync("hash-old-refresh-token", It.IsAny<CancellationToken>()))
                .ReturnsAsync(storedToken);
        }
    }
}
