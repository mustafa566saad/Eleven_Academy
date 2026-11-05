using System.Net.Http.Headers;
using FluentAssertions;
using Xunit;

namespace Eleven.Api.IntegrationTests;

public class LanguageResolutionIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Request_WithQueryParamEnglish_SetsContentLanguageHeaderToEnglish()
    {
        var response = await _client.GetAsync("/health?lang=en");

        response.Content.Headers.TryGetValues("Content-Language", out var values).Should().BeTrue();
        values!.First().Should().Be("en");
    }

    [Fact]
    public async Task Request_WithAcceptLanguageHeaderEnglish_SetsContentLanguageHeaderToEnglish()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("en-US"));

        var response = await _client.SendAsync(request);

        response.Content.Headers.TryGetValues("Content-Language", out var values).Should().BeTrue();
        values!.First().Should().Be("en");
    }

    [Fact]
    public async Task Request_WithoutLanguageSpecified_DefaultsContentLanguageHeaderToArabic()
    {
        var response = await _client.GetAsync("/health");

        response.Content.Headers.TryGetValues("Content-Language", out var values).Should().BeTrue();
        values!.First().Should().Be("ar");
    }

    [Fact]
    public async Task Request_WithQueryBeatsHeader_SetsContentLanguageToQuery()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/health?lang=ar");
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("en-US"));

        var response = await _client.SendAsync(request);

        response.Content.Headers.TryGetValues("Content-Language", out var values).Should().BeTrue();
        values!.First().Should().Be("ar");
    }
}
