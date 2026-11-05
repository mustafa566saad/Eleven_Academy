using System.Net;
using Eleven.Api.Middleware;
using Eleven.Api.Services;
using Eleven.Application.Common.Constants;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Eleven.Api.IntegrationTests.Middleware;

public class LanguageResolutionMiddlewareTests
{
    private static DefaultHttpContext CreateContext(string? queryString = null, string? acceptLanguageHeader = null)
    {
        var context = new DefaultHttpContext();

        if (!string.IsNullOrEmpty(queryString))
        {
            context.Request.QueryString = new QueryString(queryString);
        }

        if (!string.IsNullOrEmpty(acceptLanguageHeader))
        {
            context.Request.Headers.AcceptLanguage = acceptLanguageHeader;
        }

        return context;
    }

    [Fact]
    public async Task InvokeAsync_QueryBeatsHeader_WhenBothAreProvided()
    {
        // Query specifies 'en', header specifies 'ar' -> query must win
        var context = CreateContext(queryString: "?lang=en", acceptLanguageHeader: "ar");
        var languageContext = new LanguageContext(new HttpContextAccessor { HttpContext = context });

        var middleware = new LanguageResolutionMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, languageContext);

        languageContext.Language.Should().Be(SupportedLanguages.English);
        context.Response.Headers["Content-Language"].ToString().Should().Be(SupportedLanguages.English);
    }

    [Fact]
    public async Task InvokeAsync_QueryBeatsHeader_WhenQueryIsArabicAndHeaderIsEnglish()
    {
        var context = CreateContext(queryString: "?lang=ar", acceptLanguageHeader: "en-US,en;q=0.9");
        var languageContext = new LanguageContext(new HttpContextAccessor { HttpContext = context });

        var middleware = new LanguageResolutionMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, languageContext);

        languageContext.Language.Should().Be(SupportedLanguages.Arabic);
        context.Response.Headers["Content-Language"].ToString().Should().Be(SupportedLanguages.Arabic);
    }

    [Fact]
    public async Task InvokeAsync_QueryBeatsHeader_WhenQueryIsUnsupportedValue_FallsBackToArabic()
    {
        // Query has unsupported 'fr', header has 'en'.
        // Query takes priority, but because 'fr' is unsupported, it must fall back to 'ar'.
        var context = CreateContext(queryString: "?lang=fr", acceptLanguageHeader: "en");
        var languageContext = new LanguageContext(new HttpContextAccessor { HttpContext = context });

        var middleware = new LanguageResolutionMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, languageContext);

        languageContext.Language.Should().Be(SupportedLanguages.Default);
        context.Response.Headers["Content-Language"].ToString().Should().Be(SupportedLanguages.Arabic);
    }

    [Theory]
    [InlineData("en-US", "en")]
    [InlineData("en-GB", "en")]
    [InlineData("ar-EG", "ar")]
    [InlineData("ar-SA", "ar")]
    [InlineData("AR", "ar")]
    [InlineData("EN", "en")]
    public async Task InvokeAsync_HeaderParsing_NormalizesRegionalCodes(string header, string expected)
    {
        var context = CreateContext(acceptLanguageHeader: header);
        var languageContext = new LanguageContext(new HttpContextAccessor { HttpContext = context });

        var middleware = new LanguageResolutionMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, languageContext);

        languageContext.Language.Should().Be(expected);
        context.Response.Headers["Content-Language"].ToString().Should().Be(expected);
    }

    [Fact]
    public async Task InvokeAsync_HeaderParsing_HonorsQualityValues()
    {
        // fr is highest (q=0.9) but unsupported; en is next (q=0.8) and supported; de is lowest (q=0.7)
        var context = CreateContext(acceptLanguageHeader: "fr-CH, fr;q=0.9, en;q=0.8, de;q=0.7");
        var languageContext = new LanguageContext(new HttpContextAccessor { HttpContext = context });

        var middleware = new LanguageResolutionMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, languageContext);

        languageContext.Language.Should().Be("en");
        context.Response.Headers["Content-Language"].ToString().Should().Be("en");
    }

    [Fact]
    public async Task InvokeAsync_HeaderParsing_ChoosesHighestQualitySupportedLanguage()
    {
        // ar is q=0.5, en is q=0.95 -> en should be selected
        var context = CreateContext(acceptLanguageHeader: "ar;q=0.5, en;q=0.95");
        var languageContext = new LanguageContext(new HttpContextAccessor { HttpContext = context });

        var middleware = new LanguageResolutionMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, languageContext);

        languageContext.Language.Should().Be("en");
        context.Response.Headers["Content-Language"].ToString().Should().Be("en");
    }

    [Fact]
    public async Task InvokeAsync_HeaderParsing_IgnoresQualityZero()
    {
        // en has q=0 (not acceptable), ar has q=0.6 -> ar must be chosen
        var context = CreateContext(acceptLanguageHeader: "en;q=0, ar;q=0.6");
        var languageContext = new LanguageContext(new HttpContextAccessor { HttpContext = context });

        var middleware = new LanguageResolutionMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, languageContext);

        languageContext.Language.Should().Be("ar");
        context.Response.Headers["Content-Language"].ToString().Should().Be("ar");
    }

    [Theory]
    [InlineData("es")]
    [InlineData("de-DE, it;q=0.9")]
    [InlineData("zh-CN, ja;q=0.8")]
    public async Task InvokeAsync_UnsupportedHeaderLanguages_FallBackToArabic(string unsupportedHeader)
    {
        var context = CreateContext(acceptLanguageHeader: unsupportedHeader);
        var languageContext = new LanguageContext(new HttpContextAccessor { HttpContext = context });

        var middleware = new LanguageResolutionMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, languageContext);

        languageContext.Language.Should().Be(SupportedLanguages.Default);
        context.Response.Headers["Content-Language"].ToString().Should().Be("ar");
    }

    [Fact]
    public async Task InvokeAsync_DefaultArabic_WhenNoQueryAndNoHeaderProvided()
    {
        var context = CreateContext();
        var languageContext = new LanguageContext(new HttpContextAccessor { HttpContext = context });

        var middleware = new LanguageResolutionMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, languageContext);

        languageContext.Language.Should().Be(SupportedLanguages.Default);
        context.Response.Headers["Content-Language"].ToString().Should().Be("ar");
    }

    [Fact]
    public async Task InvokeAsync_DefaultArabic_WhenQueryIsEmptyAndHeaderIsEmpty()
    {
        var context = CreateContext(queryString: "?lang=", acceptLanguageHeader: "");
        var languageContext = new LanguageContext(new HttpContextAccessor { HttpContext = context });

        var middleware = new LanguageResolutionMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, languageContext);

        languageContext.Language.Should().Be(SupportedLanguages.Default);
        context.Response.Headers["Content-Language"].ToString().Should().Be("ar");
    }

    [Fact]
    public void LanguageContext_WithExplicitLanguageConstructor_ReturnsSpecifiedLanguage()
    {
        var context = new LanguageContext("en");
        context.Language.Should().Be("en");
    }
}
