using Auth_web_api.Models;
using Auth_web_api.Services.Implementations;
using Auth_web_api.Services.Interfaces;
using Microsoft.AspNetCore.Identity;

namespace Auth_web_api.ExtensionMethod
{
    public static class ServiceExtensions
    {
        public static IServiceCollection AddServices(this IServiceCollection services)
        {
            services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
            services.AddScoped<ITokenService, TokenService>();
            services.AddScoped<IAuthService, AuthService>();

            return services;
        }
    }
}
