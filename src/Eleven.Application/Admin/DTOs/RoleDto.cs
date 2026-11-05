namespace Eleven.Application.Admin.DTOs;

public record RoleDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsSystem,
    int UserCount,
    IReadOnlyList<string> Permissions);

public record PermissionDto(
    Guid Id,
    string Code,
    string Description,
    string Module);

