using Auth_web_api.DTOs;
using Auth_web_api.Exception;
using Auth_web_api.Models;
using Auth_web_api.Options;
using Auth_web_api.Repositories.Interfaces;
using Auth_web_api.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Auth_web_api.Services.Implementations
{
    public class AuthService : IAuthService
    {
        private const string DefaultRoleName = "User";

        private readonly IUserRepository _userRepository;
        private readonly IRoleRepository _roleRepository;
        private readonly IRefreshTokenRepository _refreshTokenRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IPasswordHasher<User> _passwordHasher;
        private readonly ITokenService _tokenService;
        private readonly JwtOptions _jwtOptions;

        public AuthService(
            IUserRepository userRepository,
            IRoleRepository roleRepository,
            IRefreshTokenRepository refreshTokenRepository,
            IUnitOfWork unitOfWork,
            IPasswordHasher<User> passwordHasher,
            ITokenService tokenService,
            IOptions<JwtOptions> jwtOptions)
        {
            _userRepository = userRepository;
            _roleRepository = roleRepository;
            _refreshTokenRepository = refreshTokenRepository;
            _unitOfWork = unitOfWork;
            _passwordHasher = passwordHasher;
            _tokenService = tokenService;
            _jwtOptions = jwtOptions.Value;
        }

        public async Task<UserResponse> RegisterAsync(
            RegisterRequest request,
            CancellationToken cancellationToken = default)
        {
            var email = NormalizeEmail(request.Email);

            if (await _userRepository.ExistsByEmailAsync(email, cancellationToken))
            {
                throw new ConflictException("An account with this email already exists.");
            }

            var user = new User
            {
                FullName = request.FullName.Trim(),
                Email = email,
                IsActive = true,
                IsEmailConfirmed = false,
                CreatedAt = DateTimeOffset.UtcNow
            };

            user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

            var role = await _roleRepository.GetByNameAsync(DefaultRoleName, cancellationToken);
            if (role is null)
            {
                role = new Role { Name = DefaultRoleName };
                await _roleRepository.AddAsync(role, cancellationToken);
            }

            user.UserRoles.Add(new UserRole
            {
                User = user,
                Role = role
            });

            await _userRepository.AddAsync(user, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return MapToUserResponse(user);
        }

        public async Task<AuthResponse> LoginAsync(
            LoginRequest request,
            CancellationToken cancellationToken = default)
        {
            var email = NormalizeEmail(request.Email);
            var user = await _userRepository.GetByEmailAsync(email, cancellationToken);

            if (user is null)
            {
                throw new UnauthorizedException("Invalid email or password.");
            }

            if (!user.IsActive)
            {
                throw new ForbiddenException("Account is deactivated.");
            }

            var now = DateTimeOffset.UtcNow;

            if (user.LockoutEndsAt is not null && user.LockoutEndsAt > now)
            {
                throw new UnauthorizedException("Account is temporarily locked. Please try again later.");
            }

            var verification = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);

            if (verification == PasswordVerificationResult.Failed)
            {
                user.FailedLoginCount += 1;

                if (user.FailedLoginCount >= _jwtOptions.MaxFailedLoginAttempts)
                {
                    user.LockoutEndsAt = now.AddMinutes(_jwtOptions.LockoutMinutes);
                    user.FailedLoginCount = 0;
                }

                user.UpdatedAt = now;
                _userRepository.Update(user);
                await _unitOfWork.SaveChangesAsync(cancellationToken);

                throw new UnauthorizedException("Invalid email or password.");
            }

            if (verification == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);
            }

            user.FailedLoginCount = 0;
            user.LockoutEndsAt = null;
            user.UpdatedAt = now;

            return await IssueTokensAsync(user, cancellationToken);
        }

        public async Task<AuthResponse> RefreshTokenAsync(
            RefreshTokenRequest request,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(request.RefreshToken))
            {
                throw new BadRequestException("Refresh token is required.");
            }

            var tokenHash = _tokenService.HashRefreshToken(request.RefreshToken);
            var storedToken = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);

            if (storedToken is null)
            {
                throw new UnauthorizedException("Invalid refresh token.");
            }

            if (storedToken.RevokedAt is not null)
            {
                throw new UnauthorizedException("Refresh token has already been revoked.");
            }

            var now = DateTimeOffset.UtcNow;

            if (storedToken.ExpiresAt <= now)
            {
                throw new UnauthorizedException("Refresh token has expired.");
            }

            if (storedToken.User is null || !storedToken.User.IsActive)
            {
                throw new UnauthorizedException("Account is not active.");
            }

            storedToken.RevokedAt = now;
            _refreshTokenRepository.Update(storedToken);

            return await IssueTokensAsync(storedToken.User, cancellationToken);
        }

        public async Task RevokeTokenAsync(
            RefreshTokenRequest request,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(request.RefreshToken))
            {
                throw new BadRequestException("Refresh token is required.");
            }

            var tokenHash = _tokenService.HashRefreshToken(request.RefreshToken);
            var storedToken = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);

            if (storedToken is null || storedToken.RevokedAt is not null)
            {
                return;
            }

            storedToken.RevokedAt = DateTimeOffset.UtcNow;
            _refreshTokenRepository.Update(storedToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        private async Task<AuthResponse> IssueTokensAsync(User user, CancellationToken cancellationToken)
        {
            var (accessToken, accessTokenExpiresAt) = _tokenService.GenerateAccessToken(user);
            var (refreshToken, refreshTokenExpiresAt) = _tokenService.GenerateRefreshToken();

            var refreshTokenEntity = new RefreshToken
            {
                UserId = user.Id,
                TokenHash = _tokenService.HashRefreshToken(refreshToken),
                CreatedAt = DateTimeOffset.UtcNow,
                ExpiresAt = refreshTokenExpiresAt
            };

            await _refreshTokenRepository.AddAsync(refreshTokenEntity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return new AuthResponse
            {
                AccessToken = accessToken,
                AccessTokenExpiresAt = accessTokenExpiresAt,
                RefreshToken = refreshToken,
                RefreshTokenExpiresAt = refreshTokenExpiresAt,
                User = MapToUserResponse(user)
            };
        }

        private static string NormalizeEmail(string email)
        {
            return email.Trim().ToLowerInvariant();
        }

        private static UserResponse MapToUserResponse(User user)
        {
            return new UserResponse
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email,
                IsEmailConfirmed = user.IsEmailConfirmed,
                IsActive = user.IsActive,
                CreatedAt = user.CreatedAt
            };
        }
    }
}
