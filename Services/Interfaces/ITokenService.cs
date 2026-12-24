using Auth_web_api.Models;

namespace Auth_web_api.Services.Interfaces
{
    public interface ITokenService
    {
        (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user);

        (string Token, DateTimeOffset ExpiresAt) GenerateRefreshToken();

        string HashRefreshToken(string token);
    }
}
