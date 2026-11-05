using Eleven.Application.Admin.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;

namespace Eleven.Application.Admin.Users.Queries;

public record GetAdminUsersQuery(
    int Page = 1,
    int PageSize = 10,
    string? Search = null,
    string? Role = null,
    bool? IsActive = null) : IQuery<PagedResult<AdminUserDto>>;

public class GetAdminUsersQueryHandler : IQueryHandler<GetAdminUsersQuery, PagedResult<AdminUserDto>>
{
    private readonly IAdminUserService _adminUserService;

    public GetAdminUsersQueryHandler(IAdminUserService adminUserService)
    {
        _adminUserService = adminUserService;
    }

    public Task<Result<PagedResult<AdminUserDto>>> HandleAsync(GetAdminUsersQuery query, CancellationToken cancellationToken = default)
    {
        return _adminUserService.GetUsersAsync(
            query.Page,
            query.PageSize,
            query.Search,
            query.Role,
            query.IsActive,
            cancellationToken);
    }
}

