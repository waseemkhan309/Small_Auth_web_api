using Auth_web_api.Models;
using Auth_web_api.Repositories.Implementations;
using Auth_web_api.Tests.TestHelpers;

namespace Auth_web_api.Tests.Repositories
{
    public class RefreshTokenRepositoryTests
    {
        [Fact]
        public async Task GetByTokenHashAsync_ReturnsTokenWithUserRolesAndPermissions()
        {
            var databaseName = Guid.NewGuid().ToString();
            var tokenHash = "token-hash";
            Guid userId;

            await using (var seedContext = TestDbContextFactory.Create(databaseName))
            {
                var user = CreateUser("jane@example.com", "Admin", "users.read");
                var token = new RefreshToken
                {
                    UserId = user.Id,
                    User = user,
                    TokenHash = tokenHash,
                    CreatedAt = DateTimeOffset.UtcNow,
                    ExpiresAt = DateTimeOffset.UtcNow.AddDays(7)
                };

                seedContext.Users.Add(user);
                seedContext.RefreshTokens.Add(token);
                await seedContext.SaveChangesAsync();
                userId = user.Id;
            }

            await using (var context = TestDbContextFactory.Create(databaseName))
            {
                var repository = new RefreshTokenRepository(context);

                var token = await repository.GetByTokenHashAsync(tokenHash);

                Assert.NotNull(token);
                Assert.Equal(tokenHash, token!.TokenHash);
                Assert.NotNull(token.User);
                Assert.Equal(userId, token.User.Id);

                var role = Assert.Single(token.User.UserRoles).Role;
                Assert.Equal("Admin", role.Name);
                Assert.Equal("users.read", Assert.Single(role.RolePermissions).Permission.Name);
            }
        }

        [Fact]
        public async Task GetByTokenHashAsync_WhenTokenDoesNotExist_ReturnsNull()
        {
            await using var context = TestDbContextFactory.Create();
            var repository = new RefreshTokenRepository(context);

            var token = await repository.GetByTokenHashAsync("missing");

            Assert.Null(token);
        }

        [Fact]
        public async Task Update_ThenSaveChanges_PersistsRevocation()
        {
            var databaseName = Guid.NewGuid().ToString();
            var tokenHash = "token-hash";
            var revokedAt = DateTimeOffset.UtcNow;

            await using (var seedContext = TestDbContextFactory.Create(databaseName))
            {
                var user = CreateUser("jane@example.com", "User", "users.read");
                var token = new RefreshToken
                {
                    UserId = user.Id,
                    User = user,
                    TokenHash = tokenHash,
                    CreatedAt = DateTimeOffset.UtcNow,
                    ExpiresAt = DateTimeOffset.UtcNow.AddDays(7)
                };

                seedContext.Users.Add(user);
                seedContext.RefreshTokens.Add(token);
                await seedContext.SaveChangesAsync();
            }

            await using (var updateContext = TestDbContextFactory.Create(databaseName))
            {
                var repository = new RefreshTokenRepository(updateContext);
                var token = await repository.GetByTokenHashAsync(tokenHash);
                Assert.NotNull(token);

                token!.RevokedAt = revokedAt;
                repository.Update(token);
                await updateContext.SaveChangesAsync();
            }

            await using (var assertContext = TestDbContextFactory.Create(databaseName))
            {
                var repository = new RefreshTokenRepository(assertContext);
                var token = await repository.GetByTokenHashAsync(tokenHash);

                Assert.NotNull(token);
                Assert.Equal(revokedAt, token!.RevokedAt);
            }
        }

        private static User CreateUser(string email, string roleName, string permissionName)
        {
            var permission = new Permission { Name = permissionName };
            var role = new Role { Name = roleName };
            role.RolePermissions.Add(new RolePermission { Permission = permission });

            var user = new User
            {
                FullName = "Jane Doe",
                Email = email,
                PasswordHash = "hash"
            };
            user.UserRoles.Add(new UserRole { User = user, Role = role });

            return user;
        }
    }
}
