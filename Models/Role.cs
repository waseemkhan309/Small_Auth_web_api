namespace Auth_web_api.Models
{
    public class Role
    {
        public Guid Id { get; set; } =  Guid.NewGuid();

        public string Name { get; set; } = string.Empty;

        public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();

        public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
    }
}
