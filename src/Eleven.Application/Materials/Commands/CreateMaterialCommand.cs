using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Materials.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;
using FluentValidation;

namespace Eleven.Application.Materials.Commands;

public sealed record CreateMaterialCommand(
    Guid CohortId,
    string Title,
    string? Description,
    MaterialType Type,
    Stream? FileStream,
    string? FileName) : ICommand<MaterialDto>;

public class CreateMaterialCommandValidator : AbstractValidator<CreateMaterialCommand>
{
    public CreateMaterialCommandValidator()
    {
        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("Cohort ID is required.");

        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Material title is required.")
            .MaximumLength(200).WithMessage("Material title cannot exceed 200 characters.");

        RuleFor(x => x.Description)
            .MaximumLength(2000).WithMessage("Material description cannot exceed 2000 characters.")
            .When(x => x.Description is not null);

        RuleFor(x => x.Type)
            .IsInEnum().WithMessage("Invalid material type.");

        RuleFor(x => x.FileStream)
            .NotNull()
            .OverridePropertyName("File")
            .WithMessage("Material file is required.");

        RuleFor(x => x.FileName)
            .NotEmpty()
            .OverridePropertyName("File")
            .WithMessage("Material file name is required.")
            .When(x => x.FileStream is not null);
    }
}

public class CreateMaterialCommandHandler(IMaterialService materialService)
    : ICommandHandler<CreateMaterialCommand, MaterialDto>
{
    public Task<Result<MaterialDto>> HandleAsync(
        CreateMaterialCommand command,
        CancellationToken cancellationToken = default)
    {
        return materialService.CreateAsync(
            command.CohortId,
            command.Title,
            command.Description,
            command.Type,
            command.FileStream!,
            command.FileName!,
            cancellationToken);
    }
}
