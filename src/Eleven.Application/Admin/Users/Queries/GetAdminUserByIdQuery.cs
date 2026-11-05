using Eleven.Application.Admin.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;

namespace Eleven.Application.Admin.Users.Queries;

public record GetAdminUserByIdQuery(Guid UserId) : IQuery<AdminUserDetailDto>;

public class GetAdminUserByIdQueryHandler : IQueryHandler<GetAdminUserByIdQuery, AdminUserDetailDto>
{
    private readonly IAdminUserService _adminUserService;

    public GetAdminUserByIdQueryHandler(IAdminUserService adminUserService)
    {
        _adminUserService = adminUserService;
    }

    public Task<Result<AdminUserDetailDto>> HandleAsync(GetAdminUserByIdQuery query, CancellationToken cancellationToken = default)
    {
        return _adminUserService.GetUserByIdAsync(query.UserId, cancellationToken);
    }
}

