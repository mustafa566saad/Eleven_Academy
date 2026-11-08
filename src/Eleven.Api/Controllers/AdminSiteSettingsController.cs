using Eleven.Application.Common.Dispatcher;
using Eleven.Application.SiteSettings.Commands;
using Eleven.Application.SiteSettings.DTOs;
using Eleven.Application.SiteSettings.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/site-settings")]
public class AdminSiteSettingsController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminSiteSettingsController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Get all site settings with full bilingual translation data.
    /// </summary>
    [HttpGet]
    [HasPermission(Permissions.SiteSettingsManage)]
    [ProducesResponseType(typeof(IReadOnlyList<SiteSettingDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var query = new GetSiteSettingsQuery();
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Get a specific site setting by its unique key.
    /// </summary>
    [HttpGet("{key}")]
    [HasPermission(Permissions.SiteSettingsManage)]
    [ProducesResponseType(typeof(SiteSettingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByKey(string key, CancellationToken cancellationToken)
    {
        var query = new GetSiteSettingByKeyQuery(key);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Create a new site setting with bilingual translations (Arabic is mandatory; English is optional with Arabic fallback).
    /// </summary>
    [HttpPost]
    [HasPermission(Permissions.SiteSettingsManage)]
    [ProducesResponseType(typeof(SiteSettingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateSiteSettingRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateSiteSettingCommand(
            request.Key,
            request.ValueType,
            request.Value,
            request.IsPublic,
            request.Description,
            request.Translations);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Update an existing site setting and its translations.
    /// </summary>
    [HttpPut("{key}")]
    [HasPermission(Permissions.SiteSettingsManage)]
    [ProducesResponseType(typeof(SiteSettingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(string key, [FromBody] UpdateSiteSettingRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateSiteSettingCommand(
            key,
            request.ValueType,
            request.Value,
            request.IsPublic,
            request.Description,
            request.Translations);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Delete a site setting by its key.
    /// </summary>
    [HttpDelete("{key}")]
    [HasPermission(Permissions.SiteSettingsManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(string key, CancellationToken cancellationToken)
    {
        var command = new DeleteSiteSettingCommand(key);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(Result.Failure(result.Error));
        }

        return NoContent();
    }
}

/// <summary>
/// Payload to create a site setting.
/// </summary>
/// <param name="Key" example="academy.name">Unique identifier key for the setting.</param>
/// <param name="ValueType" example="Text">Optional value type indicator (Text, Json, Number).</param>
/// <param name="Value" example="">Optional non-translated fallback value.</param>
/// <param name="IsPublic" example="true">Whether this setting is accessible publicly.</param>
/// <param name="Description" example="Official academy name displayed in header">Administrative note.</param>
/// <param name="Translations">Localized values (Arabic 'ar' is required, English 'en' is optional).</param>
public record CreateSiteSettingRequest(
    string Key,
    string? ValueType,
    string? Value,
    bool IsPublic,
    string? Description,
    IReadOnlyList<SiteSettingTranslationDto> Translations);

/// <summary>
/// Payload to update an existing site setting.
/// </summary>
/// <param name="ValueType" example="Text">Optional value type indicator.</param>
/// <param name="Value" example="">Optional non-translated fallback value.</param>
/// <param name="IsPublic" example="true">Whether this setting is accessible publicly.</param>
/// <param name="Description" example="Updated description">Administrative note.</param>
/// <param name="Translations">Updated localized values (Arabic 'ar' is required, English 'en' is optional).</param>
public record UpdateSiteSettingRequest(
    string? ValueType,
    string? Value,
    bool IsPublic,
    string? Description,
    IReadOnlyList<SiteSettingTranslationDto> Translations);
