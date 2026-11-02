using Eleven.Application.Common.Dispatcher;
using Eleven.Domain.Common;
using FluentAssertions;
using FluentValidation;
using NSubstitute;
using Xunit;

namespace Eleven.Application.Tests.Dispatcher;

public record PingCommand(string Message) : ICommand<string>;

public class PingCommandHandler : ICommandHandler<PingCommand, string>
{
    public Task<Result<string>> HandleAsync(PingCommand command, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result<string>.Success($"Pong: {command.Message}"));
    }
}

public class PingCommandValidator : AbstractValidator<PingCommand>
{
    public PingCommandValidator()
    {
        RuleFor(x => x.Message).NotEmpty().WithMessage("Message cannot be empty.");
    }
}

public record GetServerTimeQuery : IQuery<DateTime>;

public class GetServerTimeQueryHandler : IQueryHandler<GetServerTimeQuery, DateTime>
{
    public Task<Result<DateTime>> HandleAsync(GetServerTimeQuery query, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result<DateTime>.Success(DateTime.UtcNow));
    }
}

public class DispatcherTests
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IDispatcher _dispatcher;

    public DispatcherTests()
    {
        _serviceProvider = Substitute.For<IServiceProvider>();

        _serviceProvider.GetService(typeof(ICommandHandler<PingCommand, string>))
            .Returns(new PingCommandHandler());

        _serviceProvider.GetService(typeof(IValidator<PingCommand>))
            .Returns(new PingCommandValidator());

        _serviceProvider.GetService(typeof(IQueryHandler<GetServerTimeQuery, DateTime>))
            .Returns(new GetServerTimeQueryHandler());

        _dispatcher = new Eleven.Application.Common.Dispatcher.Dispatcher(_serviceProvider);
    }

    [Fact]
    public async Task SendAsync_ValidCommand_ShouldReturnSuccess()
    {
        var command = new PingCommand("Hello");

        var result = await _dispatcher.SendAsync(command);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("Pong: Hello");
    }

    [Fact]
    public async Task SendAsync_InvalidCommand_ShouldReturnValidationFailure()
    {
        var command = new PingCommand("");

        var result = await _dispatcher.SendAsync(command);

        result.IsSuccess.Should().BeFalse();
        result.Error.Type.Should().Be(ErrorType.Validation);
        result.Error.Description.Should().Contain("Message cannot be empty");
    }

    [Fact]
    public async Task QueryAsync_ValidQuery_ShouldReturnSuccess()
    {
        var query = new GetServerTimeQuery();

        var result = await _dispatcher.QueryAsync(query);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }
}
