using Eleven.Application.Admin.DTOs;
using Eleven.Application.Admin.Users.Commands;
using Eleven.Application.Admin.Users.Queries;
using Eleven.Application.Common.Dispatcher;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/users")]
public class AdminUsersController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminUsersController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Get paginated list of users with optional filtering by role, status, or keyword.
    /// </summary>
    [HttpGet]
    [HasPermission(Permissions.UsersRead)]
    [ProducesResponseType(typeof(PagedResult<AdminUserDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUsers(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? search = null,
        [FromQuery] string? role = null,
        [FromQuery] bool? isActive = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetAdminUsersQuery(page, pageSize, search, role, isActive);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Get full details of a user by ID including assigned roles and permissions.
    /// </summary>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.UsersRead)]
    [ProducesResponseType(typeof(AdminUserDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUserById(Guid id, CancellationToken cancellationToken)
    {
        var query = new GetAdminUserByIdQuery(id);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Create a new user account directly by Admin.
    /// </summary>
    [HttpPost]
    [HasPermission(Permissions.UsersWrite)]
    [ProducesResponseType(typeof(AdminUserDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateUser([FromBody] CreateAdminUserRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateAdminUserCommand(
            request.Email,
            request.Password,
            request.FirstName,
            request.LastName,
            request.Phone,
            request.Roles);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Update user personal profile information.
    /// </summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.UsersWrite)]
    [ProducesResponseType(typeof(AdminUserDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateUser(Guid id, [FromBody] UpdateAdminUserRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateAdminUserCommand(id, request.FirstName, request.LastName, request.Phone);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Soft delete a user account (with SuperAdmin lockout prevention).
    /// </summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.UsersDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteUser(Guid id, CancellationToken cancellationToken)
    {
        var command = new DeleteAdminUserCommand(id);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Activate or deactivate a user account (with SuperAdmin lockout prevention).
    /// </summary>
    [HttpPost("{id:guid}/status")]
    [HasPermission(Permissions.UsersActivate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ToggleUserStatus(Guid id, [FromBody] ToggleStatusRequest request, CancellationToken cancellationToken)
    {
        var command = new ToggleUserStatusCommand(id, request.IsActive);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Update assigned roles for a user (with SuperAdmin lockout prevention).
    /// </summary>
    [HttpPost("{id:guid}/roles")]
    [HasPermission(Permissions.UsersWrite)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateUserRoles(Guid id, [FromBody] UpdateUserRolesRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateUserRolesCommand(id, request.Roles);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }
}

public record CreateAdminUserRequest(
    string Email,
    string Password,
    string FirstName,
    string LastName,
    string? Phone,
    IReadOnlyList<string> Roles);

public record UpdateAdminUserRequest(
    string FirstName,
    string LastName,
    string? Phone);

public record ToggleStatusRequest(
    bool IsActive);

public record UpdateUserRolesRequest(
    IReadOnlyList<string> Roles);

