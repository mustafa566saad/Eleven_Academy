using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Materials.Commands;

public sealed record DeleteMaterialCommand(Guid Id) : ICommand<bool>;

public class DeleteMaterialCommandValidator : AbstractValidator<DeleteMaterialCommand>
{
    public DeleteMaterialCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Material ID is required.");
    }
}

public class DeleteMaterialCommandHandler(IMaterialService materialService)
    : ICommandHandler<DeleteMaterialCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(
        DeleteMaterialCommand command,
        CancellationToken cancellationToken = default)
    {
        var result = await materialService.DeleteAsync(command.Id, cancellationToken);
        return result.IsSuccess
            ? Result.Success(true)
            : Result.Failure<bool>(result.Error);
    }
}
