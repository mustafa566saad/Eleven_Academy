using System.Net;
using System.Net.Http.Json;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Identity.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Identity;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eleven.Api.IntegrationTests.Identity;

[Collection("IntegrationTests")]
public class GoogleAuthIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task GoogleLogin_NewUser_CreatesStudentAndReturnsTokens()
    {
        var uniqueEmail = $"google.new.{Guid.NewGuid():N}@gmail.com";
        var subject = $"google-sub-{Guid.NewGuid():N}";

        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddScoped<IGoogleAuthValidator>(_ => new StubGoogleAuthValidator(
                    new Dictionary<string, Result<GoogleUserPayload>>
                    {
                        ["valid-new-token"] = Result<GoogleUserPayload>.Success(
                            new GoogleUserPayload(subject, uniqueEmail, true, "Sara", "Ahmed"))
                    }));
            });
        });

        var client = customFactory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/google", new { IdToken = "valid-new-token" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<AuthResponseDto>();
        body.Should().NotBeNull();
        body!.AccessToken.Should().NotBeNullOrWhiteSpace();
        body.RefreshToken.Should().NotBeNullOrWhiteSpace();
        body.User.Email.Should().Be(uniqueEmail);
        body.User.Roles.Should().Contain(Roles.Student);

        using var scope = customFactory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var created = await userManager.FindByEmailAsync(uniqueEmail);
        created.Should().NotBeNull();
        created!.EmailConfirmed.Should().BeTrue();
        var logins = await userManager.GetLoginsAsync(created);
        logins.Should().Contain(l => l.LoginProvider == "Google" && l.ProviderKey == subject);
    }

    [Fact]
    public async Task GoogleLogin_InvalidToken_ReturnsUnauthorized()
    {
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddScoped<IGoogleAuthValidator>(_ => new StubGoogleAuthValidator(
                    new Dictionary<string, Result<GoogleUserPayload>>()));
            });
        });

        var client = customFactory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/google", new { IdToken = "bad-token" });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GoogleLogin_EmptyToken_ReturnsBadRequest()
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/google", new { IdToken = "" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private sealed class StubGoogleAuthValidator(Dictionary<string, Result<GoogleUserPayload>> tokens)
        : IGoogleAuthValidator
    {
        public Task<Result<GoogleUserPayload>> ValidateIdTokenAsync(
            string idToken,
            CancellationToken cancellationToken = default)
        {
            if (tokens.TryGetValue(idToken, out var result))
            {
                return Task.FromResult(result);
            }

            return Task.FromResult(Result<GoogleUserPayload>.Failure(
                Error.Unauthorized("Auth.InvalidGoogleToken", "Invalid or expired Google ID token.")));
        }
    }
}
