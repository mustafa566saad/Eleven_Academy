using Eleven.Application.Pricing.Packages.DTOs;
using Eleven.Domain.Entities;

namespace Eleven.Application.Pricing.Packages.Mappers;

public static class PackageMapper
{
    public static AdminPackageDto ToAdminDto(Package package)
    {
        return new AdminPackageDto(
            Id: package.Id,
            Slug: package.Slug,
            ThumbnailStorageKey: package.ThumbnailStorageKey,
            Price: package.Price,
            IsActive: package.IsActive,
            DisplayOrder: package.DisplayOrder,
            CreatedAt: package.CreatedAt,
            UpdatedAt: package.UpdatedAt,
            Translations: package.Translations.Select(t => new PackageTranslationDto(
                LanguageCode: t.LanguageCode,
                Name: t.Name,
                Description: t.Description)).ToList());
    }
}
