using Auth_web_api.Models;
using Auth_web_api.Repositories.Implementations;
using Auth_web_api.Tests.TestHelpers;

namespace Auth_web_api.Tests.Repositories
{
    public class RoleRepositoryTests
    {
        [Fact]
        public async Task AddAsync_ThenSaveChanges_PersistsRole()
        {
            await using var context = TestDbContextFactory.Create();
            var repository = new RoleRepository(context);

            await repository.AddAsync(new Role { Name = "User" });
            await context.SaveChangesAsync();

            var role = await repository.GetByNameAsync("User");

            Assert.NotNull(role);
            Assert.Equal("User", role!.Name);
        }

        [Fact]
        public async Task GetByNameAsync_WhenRoleDoesNotExist_ReturnsNull()
        {
            await using var context = TestDbContextFactory.Create();
            var repository = new RoleRepository(context);

            var role = await repository.GetByNameAsync("Missing");

            Assert.Null(role);
        }
    }
}
