using Eleven.Application.Pricing.Packages.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IPackageService
{
    Task<Result<PagedResult<AdminPackageDto>>> GetAdminPackagesAsync(
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<AdminPackageDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<AdminPackageDto>> CreateAsync(
        string slug,
        decimal price,
        bool isActive,
        int? displayOrder,
        IReadOnlyList<PackageTranslationDto> translations,
        CancellationToken cancellationToken = default);

    Task<Result<AdminPackageDto>> UpdateAsync(
        Guid id,
        string slug,
        decimal price,
        bool isActive,
        int displayOrder,
        IReadOnlyList<PackageTranslationDto> translations,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
