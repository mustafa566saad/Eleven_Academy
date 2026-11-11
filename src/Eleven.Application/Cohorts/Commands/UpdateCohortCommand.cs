using Eleven.Application.Cohorts.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;
using FluentValidation;

namespace Eleven.Application.Cohorts.Commands;

public record UpdateCohortCommand(
    Guid Id,
    Guid CourseId,
    string Code,
    DateOnly StartDate,
    DateOnly EndDate,
    int? Capacity,
    CohortStatus Status,
    string? Location,
    string? Notes) : ICommand<CohortDto>;

public class UpdateCohortCommandValidator : AbstractValidator<UpdateCohortCommand>
{
    public UpdateCohortCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Cohort ID is required.");

        RuleFor(x => x.CourseId)
            .NotEmpty().WithMessage("Course ID is required.");

        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("Cohort code is required.")
            .MaximumLength(50).WithMessage("Cohort code cannot exceed 50 characters.");

        RuleFor(x => x.EndDate)
            .GreaterThan(x => x.StartDate).WithMessage("End date must be greater than start date.");

        RuleFor(x => x.Capacity)
            .GreaterThanOrEqualTo(1)
            .When(x => x.Capacity.HasValue)
            .WithMessage("Capacity must be at least 1.");
    }
}

public class UpdateCohortCommandHandler : ICommandHandler<UpdateCohortCommand, CohortDto>
{
    private readonly ICohortService _cohortService;

    public UpdateCohortCommandHandler(ICohortService cohortService)
    {
        _cohortService = cohortService;
    }

    public async Task<Result<CohortDto>> HandleAsync(UpdateCohortCommand command, CancellationToken cancellationToken = default)
    {
        return await _cohortService.UpdateAsync(
            command.Id,
            command.CourseId,
            command.Code,
            command.StartDate,
            command.EndDate,
            command.Capacity,
            command.Status,
            command.Location,
            command.Notes,
            cancellationToken);
    }
}
