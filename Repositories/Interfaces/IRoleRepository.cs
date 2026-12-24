using Auth_web_api.Models;

namespace Auth_web_api.Repositories.Interfaces
{
    public interface IRoleRepository
    {
        Task<Role?> GetByNameAsync(string name, CancellationToken cancellationToken = default);

        Task AddAsync(Role role, CancellationToken cancellationToken = default);
    }
}
