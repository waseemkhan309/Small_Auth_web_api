namespace Auth_web_api.Models
{
    public class UserRole
    {
        public Guid UserId { get; set; }

        public int RoleId { get; set; }

        public User User { get; set; } = null!;

        public Role Role { get; set; } = null!;
    }
}
