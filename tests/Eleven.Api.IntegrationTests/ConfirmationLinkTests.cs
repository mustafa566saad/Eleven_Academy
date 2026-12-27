using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Infrastructure.Notifications;
using Microsoft.AspNetCore.Hosting;
using Eleven.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace Eleven.Api.IntegrationTests;

public class ConfirmationLinkTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task RegistrationRejectsMissingPhone()
    {
        using var isolated = factory.WithWebHostBuilder(_ => { });
        using var client = isolated.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/Auth/register", new
        {
            email = $"missing-{Guid.NewGuid():N}@example.com", password = "TestPass123!",
            firstName = "Test", lastName = "Student", address = "Gleem"
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("phone", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RegistrationRejectsMissingAddress()
    {
        using var isolated = factory.WithWebHostBuilder(_ => { });
        using var client = isolated.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/Auth/register", new
        {
            email = $"missing-{Guid.NewGuid():N}@example.com", password = "TestPass123!", firstName = "Test", lastName = "Student", phone = "01012345678"
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("address", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DisabledMailDoesNotCreateUnverifiableAccounts()
    {
        using var disabled = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddScoped<IEmailService, SmtpEmailService>()));
        using var client = disabled.CreateClient();
        var email = $"disabled-{Guid.NewGuid():N}@example.com";
        var registration = await client.PostAsJsonAsync("/api/v1/Auth/register", new
        {
            email, password = "TestPass123!", firstName = "Test", lastName = "Student", phone = "01012345678", address = "  شارع الاختبار، الإسكندرية  "
        });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, registration.StatusCode);
        var resend = await client.PostAsJsonAsync("/api/v1/Auth/resend-confirmation", new { email });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resend.StatusCode);
        using var scope = disabled.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByEmailAsync(email));
    }

    [Fact]
    public async Task ConcurrentRegistrationCreatesOneStudent()
    {
        using var isolated = factory.WithWebHostBuilder(_ => { });
        using var client = isolated.CreateClient();
        var request = new
        {
            email = $"race-{Guid.NewGuid():N}@example.com", password = "TestPass123!", firstName = "Test", lastName = "Student", phone = "01012345678", address = "  شارع الاختبار، الإسكندرية  "
        };
        var responses = await Task.WhenAll(
            client.PostAsJsonAsync("/api/v1/Auth/register", request),
            client.PostAsJsonAsync("/api/v1/Auth/register", request));
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EmailLinkConfirmsRegisteredUser(bool resend)
    {
        using var client = factory.CreateClient();
        var mail = factory.Services.GetRequiredService<FakeEmailService>();
        var email = $"confirm-{Guid.NewGuid():N}@example.com";
        var registration = await client.PostAsJsonAsync("/api/v1/Auth/register", new
        {
            email, password = "TestPass123!", firstName = "Test", lastName = "Student", phone = "01012345678", address = "  شارع الاختبار، الإسكندرية  "
        });
        registration.EnsureSuccessStatusCode();
        var result = await registration.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.True(result.GetProperty("requiresEmailConfirmation").GetBoolean());
        Assert.False(result.TryGetProperty("accessToken", out _));
        Assert.False(result.TryGetProperty("refreshToken", out _));
        var credentials = new { email, password = "TestPass123!" };
        var blocked = await client.PostAsJsonAsync("/api/v1/Auth/login", credentials);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Contains("Auth.EmailNotConfirmed", await blocked.Content.ReadAsStringAsync());

        var duplicate = await client.PostAsJsonAsync("/api/v1/Auth/register", new
        {
            email = email.ToUpperInvariant(), password = "OtherPass123!", firstName = "Other", lastName = "Student", phone = "01012345678", address = "  شارع الاختبار، الإسكندرية  "
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Contains("Auth.EmailAlreadyExists", await duplicate.Content.ReadAsStringAsync());
        if (resend)
        {
            var response = await client.PostAsJsonAsync("/api/v1/Auth/resend-confirmation", new { email });
            response.EnsureSuccessStatusCode();
        }

        var messages = mail.SentEmails.Where(m => m.To == email).ToArray();
        Assert.Equal(resend ? 2 : 1, messages.Length);
        var message = messages.Last();
        Assert.True(message.IsHtml);
        var href = Regex.Match(message.Body, """href=["']([^"']+)["']""").Groups[1].Value;
        var link = new Uri(WebUtility.HtmlDecode(href), UriKind.Absolute);
        Assert.Equal("https", link.Scheme);
        Assert.Equal("eleven-academy-front-end.elevenacademy11m.workers.dev", link.Host);
        Assert.Equal("/ar/confirm-email", link.AbsolutePath);
        var query = QueryHelpers.ParseQuery(link.Query);
        Assert.False(string.IsNullOrEmpty(query["token"]));
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByEmailAsync(email);
            Assert.NotNull(user);
            Assert.False(user.EmailConfirmed);
            Assert.Equal("01012345678", user.Phone);
            Assert.Equal("شارع الاختبار، الإسكندرية", user.Address);
            Assert.Equal(user.Id.ToString(), query["userId"].ToString());
        }

        // The frontend forwards these parameters to the API.
        var confirmation = await client.GetAsync("/api/v1/Auth/confirm-email" + link.Query);
        confirmation.EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/api/v1/Auth/login", credentials);
        login.EnsureSuccessStatusCode();
        Assert.Contains("accessToken", await login.Content.ReadAsStringAsync());
        using var verification = factory.Services.CreateScope();
        var manager = verification.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await manager.FindByEmailAsync(email))!.EmailConfirmed);
    }
}
