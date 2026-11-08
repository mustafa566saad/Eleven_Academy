using Eleven.Application.Admin.DTOs;
using Eleven.Application.Admin.Roles.Commands;
using Eleven.Application.Admin.Roles.Queries;
using Eleven.Application.Common.Dispatcher;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/roles")]
public class AdminRolesController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminRolesController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Get all roles in the system with their assigned permissions and user count.
    /// </summary>
    [HttpGet]
    [HasPermission(Permissions.RolesManage)]
    [ProducesResponseType(typeof(IReadOnlyList<RoleDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRoles(CancellationToken cancellationToken)
    {
        var query = new GetRolesQuery();
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Create a new dynamic custom role with specific permissions.
    /// </summary>
    [HttpPost]
    [HasPermission(Permissions.RolesManage)]
    [ProducesResponseType(typeof(RoleDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateRole([FromBody] CreateRoleRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateRoleCommand(request.Name, request.Description, request.Permissions);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Update custom role description and permissions.
    /// </summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.RolesManage)]
    [ProducesResponseType(typeof(RoleDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateRole(Guid id, [FromBody] UpdateRoleRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateRoleCommand(id, request.Description, request.Permissions);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Delete a custom role (system roles cannot be deleted).
    /// </summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.RolesManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteRole(Guid id, CancellationToken cancellationToken)
    {
        var command = new DeleteRoleCommand(id);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Get the catalog of all available permissions in the system grouped by module.
    /// </summary>
    [HttpGet("/api/v{version:apiVersion}/admin/permissions")]
    [HasPermission(Permissions.RolesManage)]
    [ProducesResponseType(typeof(IReadOnlyList<PermissionDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPermissions(CancellationToken cancellationToken)
    {
        var query = new GetPermissionsQuery();
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }
}

public record CreateRoleRequest(
    string Name,
    string? Description,
    IReadOnlyList<string> Permissions);

public record UpdateRoleRequest(
    string? Description,
    IReadOnlyList<string> Permissions);

