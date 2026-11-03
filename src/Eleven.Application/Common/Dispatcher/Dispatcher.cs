using Eleven.Domain.Common;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Eleven.Application.Common.Dispatcher;

public class Dispatcher : IDispatcher
{
    private readonly IServiceProvider _serviceProvider;

    public Dispatcher(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task<Result<TResult>> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var commandType = command.GetType();

        // 1. Validation pipeline step
        var validatorType = typeof(IValidator<>).MakeGenericType(commandType);
        if (_serviceProvider.GetService(validatorType) is IValidator validator)
        {
            var context = new ValidationContext<object>(command);
            var validationResult = await validator.ValidateAsync(context, cancellationToken);
            if (!validationResult.IsValid)
            {
                var errorMessages = string.Join("; ", validationResult.Errors.Select(e => $"{e.PropertyName}: {e.ErrorMessage}"));
                return Result<TResult>.Failure(Error.Validation("Validation.Failed", errorMessages));
            }
        }

        // 2. Resolve Handler
        var handlerType = typeof(ICommandHandler<,>).MakeGenericType(commandType, typeof(TResult));
        var handler = _serviceProvider.GetService(handlerType);
        if (handler is null)
        {
            throw new InvalidOperationException($"No command handler registered for command of type '{commandType.FullName}'.");
        }

        var method = handlerType.GetMethod(nameof(ICommandHandler<ICommand<TResult>, TResult>.HandleAsync))
            ?? throw new InvalidOperationException($"HandleAsync method not found on handler '{handlerType.FullName}'.");

        var task = (Task<Result<TResult>>)method.Invoke(handler, [command, cancellationToken])!;
        return await task;
    }

    public async Task<Result<TResult>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var queryType = query.GetType();

        // 1. Validation pipeline step
        var validatorType = typeof(IValidator<>).MakeGenericType(queryType);
        if (_serviceProvider.GetService(validatorType) is IValidator validator)
        {
            var context = new ValidationContext<object>(query);
            var validationResult = await validator.ValidateAsync(context, cancellationToken);
            if (!validationResult.IsValid)
            {
                var errorMessages = string.Join("; ", validationResult.Errors.Select(e => $"{e.PropertyName}: {e.ErrorMessage}"));
                return Result<TResult>.Failure(Error.Validation("Validation.Failed", errorMessages));
            }
        }

        // 2. Resolve Handler
        var handlerType = typeof(IQueryHandler<,>).MakeGenericType(queryType, typeof(TResult));
        var handler = _serviceProvider.GetService(handlerType);
        if (handler is null)
        {
            throw new InvalidOperationException($"No query handler registered for query of type '{queryType.FullName}'.");
        }

        var method = handlerType.GetMethod(nameof(IQueryHandler<IQuery<TResult>, TResult>.HandleAsync))
            ?? throw new InvalidOperationException($"HandleAsync method not found on handler '{handlerType.FullName}'.");

        var task = (Task<Result<TResult>>)method.Invoke(handler, [query, cancellationToken])!;
        return await task;
    }
}

