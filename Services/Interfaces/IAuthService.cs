using Auth_web_api.DTOs;

namespace Auth_web_api.Services.Interfaces
{
    public interface IAuthService
    {
        Task<UserResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

        Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

        Task<AuthResponse> RefreshTokenAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default);

        Task RevokeTokenAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default);
    }
}
