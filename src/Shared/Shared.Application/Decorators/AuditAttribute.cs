using Microsoft.Extensions.Logging;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;

namespace Shared.Application.Decorators;

/// <summary>
/// Writes an audit log entry (who ran which command and the outcome).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class AuditAttribute : Attribute, IDecoratorAttribute
{
    public Type? GetDecoratorType(Type handlerInterfaceDefinition)
    {
        if (handlerInterfaceDefinition == typeof(ICommandHandler<>))
            return typeof(AuditDecorator<>);

        if (handlerInterfaceDefinition == typeof(ICommandHandler<,>))
            return typeof(AuditDecorator<,>);

        return null;
    }
}

public sealed class AuditDecorator<TCommand> : ICommandHandler<TCommand>
    where TCommand : ICommand
{
    private readonly ICommandHandler<TCommand> _handler;
    private readonly ICurrentUser _currentUser;
    private readonly ILogger<AuditDecorator<TCommand>> _logger;

    public AuditDecorator(ICommandHandler<TCommand> handler, ICurrentUser currentUser, ILogger<AuditDecorator<TCommand>> logger)
    {
        _handler = handler;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<Result> Handle(TCommand command)
    {
        var commandName = typeof(TCommand).Name;
        var userId = _currentUser.AccountId;

        _logger.LogInformation("Audit: User {UserId} (tenant {TenantId}) executing {CommandName}", userId, _currentUser.TenantId, commandName);

        var result = await _handler.Handle(command);

        if (result.IsSuccess)
        {
            _logger.LogInformation("Audit: User {UserId} completed {CommandName} successfully", userId, commandName);
        }
        else
        {
            _logger.LogWarning("Audit: User {UserId} failed {CommandName}: {Error}", userId, commandName, result.Error);
        }

        return result;
    }
}

public sealed class AuditDecorator<TCommand, TResult> : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    private readonly ICommandHandler<TCommand, TResult> _handler;
    private readonly ICurrentUser _currentUser;
    private readonly ILogger<AuditDecorator<TCommand, TResult>> _logger;

    public AuditDecorator(ICommandHandler<TCommand, TResult> handler, ICurrentUser currentUser, ILogger<AuditDecorator<TCommand, TResult>> logger)
    {
        _handler = handler;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<Result<TResult>> Handle(TCommand command)
    {
        var commandName = typeof(TCommand).Name;
        var userId = _currentUser.AccountId;

        _logger.LogInformation("Audit: User {UserId} (tenant {TenantId}) executing {CommandName}", userId, _currentUser.TenantId, commandName);

        var result = await _handler.Handle(command);

        if (result.IsSuccess)
        {
            _logger.LogInformation("Audit: User {UserId} completed {CommandName} successfully", userId, commandName);
        }
        else
        {
            _logger.LogWarning("Audit: User {UserId} failed {CommandName}: {Error}", userId, commandName, result.Error);
        }

        return result;
    }
}
