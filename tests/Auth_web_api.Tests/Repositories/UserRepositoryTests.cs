using Auth_web_api.Models;
using Auth_web_api.Repositories.Implementations;
using Auth_web_api.Tests.TestHelpers;

namespace Auth_web_api.Tests.Repositories
{
    public class UserRepositoryTests
    {
        [Fact]
        public async Task AddAsync_ThenSaveChanges_PersistsUser()
        {
            await using var context = TestDbContextFactory.Create();
            var repository = new UserRepository(context);
            var user = new User
            {
                FullName = "Jane Doe",
                Email = "jane@example.com",
                PasswordHash = "hash"
            };

            await repository.AddAsync(user);
            await context.SaveChangesAsync();

            Assert.True(await repository.ExistsByEmailAsync("jane@example.com"));
            Assert.False(await repository.ExistsByEmailAsync("other@example.com"));
        }

        [Fact]
        public async Task GetByEmailAsync_ReturnsUserWithRolesAndPermissions()
        {
            var databaseName = Guid.NewGuid().ToString();
            Guid userId;

            await using (var seedContext = TestDbContextFactory.Create(databaseName))
            {
                var permission = new Permission { Name = "users.read" };
                var role = new Role { Name = "Admin" };
                role.RolePermissions.Add(new RolePermission { Permission = permission });

                var user = new User
                {
                    FullName = "Jane Doe",
                    Email = "jane@example.com",
                    PasswordHash = "hash"
                };
                user.UserRoles.Add(new UserRole { User = user, Role = role });

                seedContext.Users.Add(user);
                await seedContext.SaveChangesAsync();
                userId = user.Id;
            }

            await using (var context = TestDbContextFactory.Create(databaseName))
            {
                var repository = new UserRepository(context);

                var user = await repository.GetByEmailAsync("jane@example.com");

                Assert.NotNull(user);
                Assert.Equal(userId, user!.Id);

                var loadedRole = Assert.Single(user.UserRoles).Role;
                Assert.Equal("Admin", loadedRole.Name);

                var loadedPermission = Assert.Single(loadedRole.RolePermissions).Permission;
                Assert.Equal("users.read", loadedPermission.Name);
            }
        }

        [Fact]
        public async Task GetByIdAsync_WhenUserExists_ReturnsUserWithRolesAndPermissions()
        {
            var databaseName = Guid.NewGuid().ToString();
            Guid userId;

            await using (var seedContext = TestDbContextFactory.Create(databaseName))
            {
                var permission = new Permission { Name = "users.manage" };
                var role = new Role { Name = "Admin" };
                role.RolePermissions.Add(new RolePermission { Permission = permission });

                var user = new User
                {
                    FullName = "Jane Doe",
                    Email = "jane@example.com",
                    PasswordHash = "hash"
                };
                user.UserRoles.Add(new UserRole { User = user, Role = role });

                seedContext.Users.Add(user);
                await seedContext.SaveChangesAsync();
                userId = user.Id;
            }

            await using (var context = TestDbContextFactory.Create(databaseName))
            {
                var repository = new UserRepository(context);

                var user = await repository.GetByIdAsync(userId);

                Assert.NotNull(user);
                var loadedRole = Assert.Single(user!.UserRoles).Role;
                Assert.Equal("Admin", loadedRole.Name);
                Assert.Equal("users.manage", Assert.Single(loadedRole.RolePermissions).Permission.Name);
            }
        }

        [Fact]
        public async Task GetByIdAsync_WhenUserDoesNotExist_ReturnsNull()
        {
            await using var context = TestDbContextFactory.Create();
            var repository = new UserRepository(context);

            var user = await repository.GetByIdAsync(Guid.NewGuid());

            Assert.Null(user);
        }

        [Fact]
        public async Task GetByEmailAsync_WhenUserDoesNotExist_ReturnsNull()
        {
            await using var context = TestDbContextFactory.Create();
            var repository = new UserRepository(context);

            var user = await repository.GetByEmailAsync("missing@example.com");

            Assert.Null(user);
        }

        [Fact]
        public async Task Update_ThenSaveChanges_PersistsChanges()
        {
            var databaseName = Guid.NewGuid().ToString();
            Guid userId;

            await using (var seedContext = TestDbContextFactory.Create(databaseName))
            {
                var user = new User
                {
                    FullName = "Jane Doe",
                    Email = "jane@example.com",
                    PasswordHash = "hash"
                };

                seedContext.Users.Add(user);
                await seedContext.SaveChangesAsync();
                userId = user.Id;
            }

            await using (var updateContext = TestDbContextFactory.Create(databaseName))
            {
                var repository = new UserRepository(updateContext);
                var user = await repository.GetByIdAsync(userId);
                Assert.NotNull(user);

                user!.FullName = "Jane Updated";
                user.FailedLoginCount = 3;
                repository.Update(user);
                await updateContext.SaveChangesAsync();
            }

            await using (var assertContext = TestDbContextFactory.Create(databaseName))
            {
                var repository = new UserRepository(assertContext);
                var user = await repository.GetByIdAsync(userId);

                Assert.NotNull(user);
                Assert.Equal("Jane Updated", user!.FullName);
                Assert.Equal(3, user.FailedLoginCount);
            }
        }
    }
}
