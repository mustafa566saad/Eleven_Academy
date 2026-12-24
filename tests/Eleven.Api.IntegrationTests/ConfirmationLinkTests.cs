using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace Eleven.Api.IntegrationTests;

public class ConfirmationLinkTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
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
            email, password = "TestPass123!", firstName = "Test", lastName = "Student"
        });
        registration.EnsureSuccessStatusCode();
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
            Assert.Equal(user.Id.ToString(), query["userId"].ToString());
        }

        // The frontend forwards these parameters to the API.
        var confirmation = await client.GetAsync("/api/v1/Auth/confirm-email" + link.Query);
        confirmation.EnsureSuccessStatusCode();
        using var verification = factory.Services.CreateScope();
        var manager = verification.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await manager.FindByEmailAsync(email))!.EmailConfirmed);
    }
}
