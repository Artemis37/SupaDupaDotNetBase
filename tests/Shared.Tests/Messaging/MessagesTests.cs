using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Decorators;
using Shared.Application.Exceptions;
using Shared.Application.Extensions;
using Shared.Application.Infrastructure;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Shared.Tests.Messaging;

[TestFixture]
public class MessagesTests
{
    private ServiceProvider _provider;
    private IServiceScope _scope;
    private Messages _messages;

    [SetUp]
    public void SetUp()
    {
        HandlerCalls.Count = 0;

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICurrentUser>(AnonymousCurrentUser.Instance);
        services.AddMessaging(typeof(MessagesTests).Assembly);

        _provider = services.BuildServiceProvider(validateScopes: true);
        _scope = _provider.CreateScope();
        _messages = _scope.ServiceProvider.GetRequiredService<Messages>();
    }

    [TearDown]
    public void TearDown()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Test]
    public async Task Dispatch_CommandWithResult_ReturnsHandlerValueThroughDecorators()
    {
        var result = await _messages.Dispatch(new DoubleCommand { Value = 21 });

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(42));
        Assert.That(HandlerCalls.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task Dispatch_InvalidCommandWithResult_FailsWithoutCallingHandler()
    {
        var result = await _messages.Dispatch(new DoubleCommand { Value = -1 });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Does.StartWith("Validation failed").And.Contain("Value must be positive"));
        Assert.That(HandlerCalls.Count, Is.EqualTo(0));
    }

    [Test]
    public async Task Dispatch_InvalidCommand_Fails()
    {
        var result = await _messages.Dispatch(new NamedCommand { Name = "" });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(HandlerCalls.Count, Is.EqualTo(0));
    }

    [Test]
    public async Task Dispatch_ValidCommand_Succeeds()
    {
        var result = await _messages.Dispatch(new NamedCommand { Name = "ok" });

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(HandlerCalls.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task Dispatch_Query_ReturnsResult()
    {
        var result = await _messages.Dispatch(new EchoQuery { Text = "hello" });

        Assert.That(result, Is.EqualTo("hello"));
    }

    [Test]
    public void Dispatch_InvalidQuery_ThrowsRequestValidationException()
    {
        Assert.ThrowsAsync<RequestValidationException>(() => _messages.Dispatch(new EchoQuery { Text = "" }));
    }

    [Test]
    public void Dispatch_ExceptionInHandler_IsRethrownUnwrapped()
    {
        Assert.ThrowsAsync<BusinessLogicException>(() => _messages.Dispatch(new FailingCommand()));
    }
}

internal static class HandlerCalls
{
    public static int Count;
}

public class DoubleCommand : ICommand<int>
{
    [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue, ErrorMessage = "Value must be positive")]
    public int Value { get; set; }
}

[Logging]
[Validation]
[Audit]
public class DoubleCommandHandler : ICommandHandler<DoubleCommand, int>
{
    public Task<Result<int>> Handle(DoubleCommand command)
    {
        HandlerCalls.Count++;
        return Task.FromResult(Result<int>.Ok(command.Value * 2));
    }
}

public class NamedCommand : ICommand
{
    [Required]
    public string Name { get; set; } = string.Empty;
}

[Logging]
[Validation]
public class NamedCommandHandler : ICommandHandler<NamedCommand>
{
    public Task<Result> Handle(NamedCommand command)
    {
        HandlerCalls.Count++;
        return Task.FromResult(Result.Ok());
    }
}

public class EchoQuery : IQuery<string>
{
    [Required]
    public string Text { get; set; } = string.Empty;
}

[Logging]
[Validation]
public class EchoQueryHandler : IQueryHandler<EchoQuery, string>
{
    public Task<string> Handle(EchoQuery query) => Task.FromResult(query.Text);
}

public class FailingCommand : ICommand
{
}

public class FailingCommandHandler : ICommandHandler<FailingCommand>
{
    public Task<Result> Handle(FailingCommand command) => throw new BusinessLogicException("boom");
}
