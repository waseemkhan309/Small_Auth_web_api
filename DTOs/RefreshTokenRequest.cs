using System.ComponentModel.DataAnnotations;

namespace Auth_web_api.DTOs
{
    public class RefreshTokenRequest
    {
        [Required]
        public string RefreshToken { get; set; } = string.Empty;
    }
}
