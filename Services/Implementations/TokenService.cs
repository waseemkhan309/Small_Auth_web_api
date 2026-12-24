using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Auth_web_api.Models;
using Auth_web_api.Options;
using Auth_web_api.Services.Interfaces;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Auth_web_api.Services.Implementations
{
    public class TokenService : ITokenService
    {
        public const string PermissionClaimType = "permission";

        private readonly JwtOptions _options;

        public TokenService(IOptions<JwtOptions> options)
        {
            _options = options.Value;
        }

        public (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user)
        {
            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new(JwtRegisteredClaimNames.Email, user.Email),
                new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new(ClaimTypes.Name, user.FullName)
            };

            foreach (var roleName in user.UserRoles
                         .Select(ur => ur.Role.Name)
                         .Where(name => !string.IsNullOrWhiteSpace(name))
                         .Distinct())
            {
                claims.Add(new Claim(ClaimTypes.Role, roleName));
            }

            foreach (var permissionName in user.UserRoles
                         .SelectMany(ur => ur.Role.RolePermissions)
                         .Select(rp => rp.Permission.Name)
                         .Where(name => !string.IsNullOrWhiteSpace(name))
                         .Distinct())
            {
                claims.Add(new Claim(PermissionClaimType, permissionName));
            }

            var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key));
            var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

            var expiresAt = DateTimeOffset.UtcNow.AddMinutes(_options.AccessTokenMinutes);

            var jwt = new JwtSecurityToken(
                issuer: _options.Issuer,
                audience: _options.Audience,
                claims: claims,
                notBefore: DateTime.UtcNow,
                expires: expiresAt.UtcDateTime,
                signingCredentials: credentials);

            return (new JwtSecurityTokenHandler().WriteToken(jwt), expiresAt);
        }

        public (string Token, DateTimeOffset ExpiresAt) GenerateRefreshToken()
        {
            var bytes = RandomNumberGenerator.GetBytes(64);
            var token = Convert.ToBase64String(bytes);
            var expiresAt = DateTimeOffset.UtcNow.AddDays(_options.RefreshTokenDays);

            return (token, expiresAt);
        }

        public string HashRefreshToken(string token)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
    }
}
