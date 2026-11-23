using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Materials.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;
using FluentValidation;

namespace Eleven.Application.Materials.Commands;

public sealed record UpdateMaterialCommand(
    Guid Id,
    string Title,
    string? Description,
    MaterialType Type,
    int DisplayOrder) : ICommand<MaterialDto>;

public class UpdateMaterialCommandValidator : AbstractValidator<UpdateMaterialCommand>
{
    public UpdateMaterialCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Material ID is required.");

        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Material title is required.")
            .MaximumLength(200).WithMessage("Material title cannot exceed 200 characters.");

        RuleFor(x => x.Description)
            .MaximumLength(2000).WithMessage("Material description cannot exceed 2000 characters.")
            .When(x => x.Description is not null);

        RuleFor(x => x.Type)
            .IsInEnum().WithMessage("Invalid material type.");

        RuleFor(x => x.DisplayOrder)
            .GreaterThanOrEqualTo(0).WithMessage("Display order cannot be negative.");
    }
}

public class UpdateMaterialCommandHandler(IMaterialService materialService)
    : ICommandHandler<UpdateMaterialCommand, MaterialDto>
{
    public Task<Result<MaterialDto>> HandleAsync(
        UpdateMaterialCommand command,
        CancellationToken cancellationToken = default)
    {
        return materialService.UpdateMetadataAsync(
            command.Id,
            command.Title,
            command.Description,
            command.Type,
            command.DisplayOrder,
            cancellationToken);
    }
}
