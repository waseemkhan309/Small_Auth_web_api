using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Auth_web_api.Models;
using Auth_web_api.Options;
using Auth_web_api.Services.Implementations;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Auth_web_api.Tests.Services
{
    public class TokenServiceTests
    {
        private readonly JwtOptions _jwtOptions = new()
        {
            Issuer = "TestIssuer",
            Audience = "TestAudience",
            Key = "test-signing-key-that-is-at-least-thirty-two-characters-long",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        };

        private readonly TokenService _tokenService;

        public TokenServiceTests()
        {
            _tokenService = new TokenService(Microsoft.Extensions.Options.Options.Create(_jwtOptions));
        }

        [Fact]
        public void GenerateAccessToken_ContainsUserClaimsRolesAndPermissions()
        {
            var user = CreateUserWithRoleAndPermission();

            var (token, expiresAt) = _tokenService.GenerateAccessToken(user);

            Assert.False(string.IsNullOrWhiteSpace(token));
            Assert.True(expiresAt > DateTimeOffset.UtcNow);
            Assert.True(expiresAt <= DateTimeOffset.UtcNow.AddMinutes(_jwtOptions.AccessTokenMinutes + 1));

            var validationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = _jwtOptions.Issuer,
                ValidateAudience = true,
                ValidAudience = _jwtOptions.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtOptions.Key)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            };

            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(token, validationParameters, out _);

            Assert.Equal(user.Id.ToString(), principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value);
            Assert.Equal(user.Email, principal.FindFirst(JwtRegisteredClaimNames.Email)?.Value);
            Assert.Equal(user.FullName, principal.FindFirst(ClaimTypes.Name)?.Value);
            Assert.Contains(principal.FindAll(ClaimTypes.Role), c => c.Value == "Admin");
            Assert.Contains(
                principal.FindAll(TokenService.PermissionClaimType),
                c => c.Value == "users.read");
        }

        [Fact]
        public void GenerateAccessToken_DeduplicatesRolesAndPermissions()
        {
            var user = CreateUserWithRoleAndPermission();
            var duplicateRole = new Role { Name = "Admin" };
            duplicateRole.RolePermissions.Add(new RolePermission
            {
                Permission = new Permission { Name = "users.read" }
            });
            user.UserRoles.Add(new UserRole { User = user, Role = duplicateRole });

            var (token, _) = _tokenService.GenerateAccessToken(user);
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

            Assert.Single(jwt.Claims, c => c.Type == ClaimTypes.Role && c.Value == "Admin");
            Assert.Single(jwt.Claims, c => c.Type == TokenService.PermissionClaimType && c.Value == "users.read");
        }

        [Fact]
        public void GenerateRefreshToken_ReturnsUniqueTokensWithFutureExpiry()
        {
            var (firstToken, firstExpiry) = _tokenService.GenerateRefreshToken();
            var (secondToken, secondExpiry) = _tokenService.GenerateRefreshToken();

            Assert.False(string.IsNullOrWhiteSpace(firstToken));
            Assert.NotEqual(firstToken, secondToken);
            Assert.True(firstExpiry > DateTimeOffset.UtcNow);
            Assert.True(firstExpiry <= DateTimeOffset.UtcNow.AddDays(_jwtOptions.RefreshTokenDays + 1));
            Assert.True(secondExpiry > DateTimeOffset.UtcNow);
        }

        [Fact]
        public void HashRefreshToken_IsDeterministicAndReturnsSha256Hex()
        {
            const string token = "sample-refresh-token";

            var firstHash = _tokenService.HashRefreshToken(token);
            var secondHash = _tokenService.HashRefreshToken(token);
            var differentHash = _tokenService.HashRefreshToken("other-refresh-token");

            Assert.Equal(firstHash, secondHash);
            Assert.NotEqual(firstHash, differentHash);
            Assert.Equal(64, firstHash.Length);
            Assert.Matches("^[0-9a-f]+$", firstHash);
        }

        private static User CreateUserWithRoleAndPermission()
        {
            var permission = new Permission { Name = "users.read" };
            var role = new Role { Name = "Admin" };
            role.RolePermissions.Add(new RolePermission
            {
                RoleId = role.Id,
                PermissionId = permission.Id,
                Permission = permission
            });

            var user = new User
            {
                Id = Guid.NewGuid(),
                FullName = "Jane Doe",
                Email = "jane@example.com",
                PasswordHash = "hash"
            };

            user.UserRoles.Add(new UserRole
            {
                UserId = user.Id,
                RoleId = role.Id,
                Role = role
            });

            return user;
        }
    }
}
