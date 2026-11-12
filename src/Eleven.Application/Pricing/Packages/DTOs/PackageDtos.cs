namespace Eleven.Application.Pricing.Packages.DTOs;

public record PackageTranslationDto(
    string LanguageCode,
    string Name,
    string? Description);

public record AdminPackageDto(
    Guid Id,
    string Slug,
    string? ThumbnailStorageKey,
    decimal Price,
    bool IsActive,
    int DisplayOrder,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<PackageTranslationDto> Translations);

public record CreatePackageRequest(
    string Slug,
    decimal Price,
    bool IsActive,
    int? DisplayOrder,
    IReadOnlyList<PackageTranslationDto> Translations);

public record UpdatePackageRequest(
    string Slug,
    decimal Price,
    bool IsActive,
    int DisplayOrder,
    IReadOnlyList<PackageTranslationDto> Translations);
