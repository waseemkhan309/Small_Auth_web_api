using Auth_web_api.Controllers;
using Auth_web_api.DTOs;
using Auth_web_api.Exception;
using Auth_web_api.Services.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace Auth_web_api.Tests.Controllers
{
    public class AuthControllerTests
    {
        private readonly Mock<IAuthService> _authServiceMock = new();
        private readonly AuthController _controller;

        public AuthControllerTests()
        {
            _controller = new AuthController(_authServiceMock.Object);
        }

        [Fact]
        public async Task Register_WhenServiceSucceeds_ReturnsCreatedWithUser()
        {
            var request = new RegisterRequest
            {
                FullName = "Jane Doe",
                Email = "jane@example.com",
                Password = "Password123!"
            };

            var user = new UserResponse
            {
                Id = Guid.NewGuid(),
                FullName = request.FullName,
                Email = request.Email,
                IsActive = true,
                CreatedAt = DateTimeOffset.UtcNow
            };

            _authServiceMock
                .Setup(s => s.RegisterAsync(request, It.IsAny<CancellationToken>()))
                .ReturnsAsync(user);

            var result = await _controller.Register(request, CancellationToken.None);

            var objectResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(StatusCodes.Status201Created, objectResult.StatusCode);
            Assert.Same(user, objectResult.Value);
            _authServiceMock.Verify(
                s => s.RegisterAsync(request, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task Register_WhenEmailExists_PropagatesConflictException()
        {
            var request = new RegisterRequest
            {
                FullName = "Jane Doe",
                Email = "jane@example.com",
                Password = "Password123!"
            };

            _authServiceMock
                .Setup(s => s.RegisterAsync(request, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new ConflictException("An account with this email already exists."));

            await Assert.ThrowsAsync<ConflictException>(
                () => _controller.Register(request, CancellationToken.None));
        }

        [Fact]
        public async Task Login_WhenCredentialsAreValid_ReturnsOkWithAuthResponse()
        {
            var request = new LoginRequest
            {
                Email = "jane@example.com",
                Password = "Password123!"
            };

            var response = new AuthResponse
            {
                AccessToken = "access-token",
                RefreshToken = "refresh-token",
                AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(15),
                RefreshTokenExpiresAt = DateTimeOffset.UtcNow.AddDays(7),
                User = new UserResponse { Id = Guid.NewGuid(), Email = request.Email }
            };

            _authServiceMock
                .Setup(s => s.LoginAsync(request, It.IsAny<CancellationToken>()))
                .ReturnsAsync(response);

            var result = await _controller.Login(request, CancellationToken.None);

            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            Assert.Same(response, okResult.Value);
            _authServiceMock.Verify(
                s => s.LoginAsync(request, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task Login_WhenCredentialsAreInvalid_PropagatesUnauthorizedException()
        {
            var request = new LoginRequest
            {
                Email = "jane@example.com",
                Password = "WrongPassword!"
            };

            _authServiceMock
                .Setup(s => s.LoginAsync(request, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new UnauthorizedException("Invalid email or password."));

            await Assert.ThrowsAsync<UnauthorizedException>(
                () => _controller.Login(request, CancellationToken.None));
        }

        [Fact]
        public async Task Refresh_WhenTokenIsValid_ReturnsOkWithAuthResponse()
        {
            var request = new RefreshTokenRequest { RefreshToken = "refresh-token" };
            var response = new AuthResponse
            {
                AccessToken = "new-access-token",
                RefreshToken = "new-refresh-token"
            };

            _authServiceMock
                .Setup(s => s.RefreshTokenAsync(request, It.IsAny<CancellationToken>()))
                .ReturnsAsync(response);

            var result = await _controller.Refresh(request, CancellationToken.None);

            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            Assert.Same(response, okResult.Value);
            _authServiceMock.Verify(
                s => s.RefreshTokenAsync(request, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task Refresh_WhenTokenIsInvalid_PropagatesUnauthorizedException()
        {
            var request = new RefreshTokenRequest { RefreshToken = "invalid-token" };

            _authServiceMock
                .Setup(s => s.RefreshTokenAsync(request, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new UnauthorizedException("Invalid refresh token."));

            await Assert.ThrowsAsync<UnauthorizedException>(
                () => _controller.Refresh(request, CancellationToken.None));
        }

        [Fact]
        public async Task Revoke_WhenServiceSucceeds_ReturnsNoContent()
        {
            var request = new RefreshTokenRequest { RefreshToken = "refresh-token" };

            _authServiceMock
                .Setup(s => s.RevokeTokenAsync(request, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var result = await _controller.Revoke(request, CancellationToken.None);

            Assert.IsType<NoContentResult>(result);
            _authServiceMock.Verify(
                s => s.RevokeTokenAsync(request, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task Revoke_WhenTokenIsMissing_PropagatesBadRequestException()
        {
            var request = new RefreshTokenRequest { RefreshToken = string.Empty };

            _authServiceMock
                .Setup(s => s.RevokeTokenAsync(request, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new BadRequestException("Refresh token is required."));

            await Assert.ThrowsAsync<BadRequestException>(
                () => _controller.Revoke(request, CancellationToken.None));
        }
    }
}
