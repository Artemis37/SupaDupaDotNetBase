using Microsoft.Extensions.Logging;
using Shared.Application.Interfaces;
using Shared.Application.Models;

namespace Shared.Application.Decorators;

/// <summary>
/// Logs start, success and failure of a command or query handler.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class LoggingAttribute : Attribute, IDecoratorAttribute
{
    public Type? GetDecoratorType(Type handlerInterfaceDefinition)
    {
        if (handlerInterfaceDefinition == typeof(ICommandHandler<>))
            return typeof(LoggingCommandDecorator<>);

        if (handlerInterfaceDefinition == typeof(ICommandHandler<,>))
            return typeof(LoggingCommandDecorator<,>);

        if (handlerInterfaceDefinition == typeof(IQueryHandler<,>))
            return typeof(LoggingQueryDecorator<,>);

        return null;
    }
}

public sealed class LoggingCommandDecorator<TCommand> : ICommandHandler<TCommand>
    where TCommand : ICommand
{
    private readonly ICommandHandler<TCommand> _handler;
    private readonly ILogger<LoggingCommandDecorator<TCommand>> _logger;

    public LoggingCommandDecorator(ICommandHandler<TCommand> handler, ILogger<LoggingCommandDecorator<TCommand>> logger)
    {
        _handler = handler;
        _logger = logger;
    }

    public async Task<Result> Handle(TCommand command)
    {
        var commandName = typeof(TCommand).Name;
        _logger.LogInformation("Executing command: {CommandName}", commandName);

        var result = await _handler.Handle(command);

        if (result.IsFailure)
        {
            _logger.LogWarning("Command {CommandName} failed: {Error}", commandName, result.Error);
        }
        else
        {
            _logger.LogInformation("Command {CommandName} completed successfully", commandName);
        }

        return result;
    }
}

public sealed class LoggingCommandDecorator<TCommand, TResult> : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    private readonly ICommandHandler<TCommand, TResult> _handler;
    private readonly ILogger<LoggingCommandDecorator<TCommand, TResult>> _logger;

    public LoggingCommandDecorator(ICommandHandler<TCommand, TResult> handler, ILogger<LoggingCommandDecorator<TCommand, TResult>> logger)
    {
        _handler = handler;
        _logger = logger;
    }

    public async Task<Result<TResult>> Handle(TCommand command)
    {
        var commandName = typeof(TCommand).Name;
        _logger.LogInformation("Executing command: {CommandName}", commandName);

        var result = await _handler.Handle(command);

        if (result.IsFailure)
        {
            _logger.LogWarning("Command {CommandName} failed: {Error}", commandName, result.Error);
        }
        else
        {
            _logger.LogInformation("Command {CommandName} completed successfully", commandName);
        }

        return result;
    }
}

public sealed class LoggingQueryDecorator<TQuery, TResult> : IQueryHandler<TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    private readonly IQueryHandler<TQuery, TResult> _handler;
    private readonly ILogger<LoggingQueryDecorator<TQuery, TResult>> _logger;

    public LoggingQueryDecorator(IQueryHandler<TQuery, TResult> handler, ILogger<LoggingQueryDecorator<TQuery, TResult>> logger)
    {
        _handler = handler;
        _logger = logger;
    }

    public async Task<TResult> Handle(TQuery query)
    {
        var queryName = typeof(TQuery).Name;
        _logger.LogInformation("Executing query: {QueryName}", queryName);

        var result = await _handler.Handle(query);

        _logger.LogInformation("Query {QueryName} completed successfully", queryName);

        return result;
    }
}
