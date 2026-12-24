using Auth_web_api.Data;
using Microsoft.EntityFrameworkCore;

namespace Auth_web_api.Tests.TestHelpers
{
    public static class TestDbContextFactory
    {
        public static AppDbContext Create(string? databaseName = null)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName ?? Guid.NewGuid().ToString())
                .Options;

            return new AppDbContext(options);
        }
    }
}
