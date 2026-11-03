namespace Eleven.Application.Identity.DTOs;

public record UserDto(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string? Phone,
    string PreferredLanguage,
    string TimeZone,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);
