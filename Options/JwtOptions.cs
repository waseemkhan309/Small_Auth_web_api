namespace Auth_web_api.Options
{
    public class JwtOptions
    {
        public const string SectionName = "Jwt";

        public string Issuer { get; set; } = "Auth_web_api";

        public string Audience { get; set; } = "Auth_web_api";

        public string Key { get; set; } = string.Empty;

        public int AccessTokenMinutes { get; set; } = 15;

        public int RefreshTokenDays { get; set; } = 7;

        public int MaxFailedLoginAttempts { get; set; } = 5;

        public int LockoutMinutes { get; set; } = 15;
    }
}
