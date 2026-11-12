using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Packages.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using FluentValidation;

namespace Eleven.Application.Pricing.Packages.Commands;

public record CreatePackageCommand(
    string Slug,
    decimal Price,
    bool IsActive,
    int? DisplayOrder,
    IReadOnlyList<PackageTranslationDto> Translations) : ICommand<AdminPackageDto>;

public class CreatePackageCommandValidator : AbstractValidator<CreatePackageCommand>
{
    public CreatePackageCommandValidator()
    {
        RuleFor(x => x.Slug)
            .NotEmpty().WithMessage("Package slug is required.")
            .MaximumLength(200).WithMessage("Slug cannot exceed 200 characters.")
            .Matches("^[a-z0-9]+(?:-[a-z0-9]+)*$").WithMessage("Slug must consist of lowercase alphanumeric characters separated by hyphens.");

        RuleFor(x => x.Price)
            .GreaterThanOrEqualTo(0).WithMessage("Price cannot be negative.");

        RuleFor(x => x.DisplayOrder)
            .GreaterThanOrEqualTo(0)
            .When(x => x.DisplayOrder.HasValue)
            .WithMessage("Display order cannot be negative.");

        RuleFor(x => x.Translations)
            .NotEmpty().WithMessage("At least one translation is required.")
            .Must(HaveValidArabicTranslation)
            .WithMessage("Arabic translation ('ar') is required with a non-empty name.");

        RuleForEach(x => x.Translations).ChildRules(t =>
        {
            t.RuleFor(x => x.LanguageCode)
                .NotEmpty().WithMessage("Language code is required.")
                .MaximumLength(10).WithMessage("Language code cannot exceed 10 characters.");

            t.RuleFor(x => x.Name)
                .NotEmpty().WithMessage("Package name is required.")
                .MaximumLength(200).WithMessage("Name cannot exceed 200 characters.");

            t.RuleFor(x => x.Description)
                .MaximumLength(4000).WithMessage("Description cannot exceed 4000 characters.");
        });
    }

    private static bool HaveValidArabicTranslation(IReadOnlyList<PackageTranslationDto>? translations)
    {
        if (translations is null || translations.Count == 0) return false;
        var ar = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        return ar is not null && !string.IsNullOrWhiteSpace(ar.Name);
    }
}

public class CreatePackageCommandHandler(IPackageService packageService) : ICommandHandler<CreatePackageCommand, AdminPackageDto>
{
    public Task<Result<AdminPackageDto>> HandleAsync(CreatePackageCommand command, CancellationToken cancellationToken = default)
    {
        return packageService.CreateAsync(
            command.Slug,
            command.Price,
            command.IsActive,
            command.DisplayOrder,
            command.Translations,
            cancellationToken);
    }
}

public record UpdatePackageCommand(
    Guid Id,
    string Slug,
    decimal Price,
    bool IsActive,
    int DisplayOrder,
    IReadOnlyList<PackageTranslationDto> Translations) : ICommand<AdminPackageDto>;

public class UpdatePackageCommandValidator : AbstractValidator<UpdatePackageCommand>
{
    public UpdatePackageCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Package ID is required.");

        RuleFor(x => x.Slug)
            .NotEmpty().WithMessage("Package slug is required.")
            .MaximumLength(200).WithMessage("Slug cannot exceed 200 characters.")
            .Matches("^[a-z0-9]+(?:-[a-z0-9]+)*$").WithMessage("Slug must consist of lowercase alphanumeric characters separated by hyphens.");

        RuleFor(x => x.Price)
            .GreaterThanOrEqualTo(0).WithMessage("Price cannot be negative.");

        RuleFor(x => x.DisplayOrder)
            .GreaterThanOrEqualTo(0).WithMessage("Display order cannot be negative.");

        RuleFor(x => x.Translations)
            .NotEmpty().WithMessage("At least one translation is required.")
            .Must(HaveValidArabicTranslation)
            .WithMessage("Arabic translation ('ar') is required with a non-empty name.");

        RuleForEach(x => x.Translations).ChildRules(t =>
        {
            t.RuleFor(x => x.LanguageCode)
                .NotEmpty().WithMessage("Language code is required.")
                .MaximumLength(10).WithMessage("Language code cannot exceed 10 characters.");

            t.RuleFor(x => x.Name)
                .NotEmpty().WithMessage("Package name is required.")
                .MaximumLength(200).WithMessage("Name cannot exceed 200 characters.");

            t.RuleFor(x => x.Description)
                .MaximumLength(4000).WithMessage("Description cannot exceed 4000 characters.");
        });
    }

    private static bool HaveValidArabicTranslation(IReadOnlyList<PackageTranslationDto>? translations)
    {
        if (translations is null || translations.Count == 0) return false;
        var ar = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        return ar is not null && !string.IsNullOrWhiteSpace(ar.Name);
    }
}

public class UpdatePackageCommandHandler(IPackageService packageService) : ICommandHandler<UpdatePackageCommand, AdminPackageDto>
{
    public Task<Result<AdminPackageDto>> HandleAsync(UpdatePackageCommand command, CancellationToken cancellationToken = default)
    {
        return packageService.UpdateAsync(
            command.Id,
            command.Slug,
            command.Price,
            command.IsActive,
            command.DisplayOrder,
            command.Translations,
            cancellationToken);
    }
}

public record DeletePackageCommand(Guid Id) : ICommand<bool>;

public class DeletePackageCommandValidator : AbstractValidator<DeletePackageCommand>
{
    public DeletePackageCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Package ID is required.");
    }
}

public class DeletePackageCommandHandler(
    IEnumerable<IDeletionGuard<Package>> deletionGuards,
    IPackageService packageService) : ICommandHandler<DeletePackageCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(DeletePackageCommand command, CancellationToken cancellationToken = default)
    {
        foreach (var guard in deletionGuards)
        {
            var guardResult = await guard.CanDeleteAsync(command.Id, cancellationToken);
            if (!guardResult.IsSuccess)
            {
                return Result<bool>.Failure(guardResult.Error);
            }
        }

        var result = await packageService.DeleteAsync(command.Id, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result.Success(true);
    }
}
