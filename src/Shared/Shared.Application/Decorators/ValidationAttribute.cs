using System.ComponentModel.DataAnnotations;
using Shared.Application.Exceptions;
using Shared.Application.Interfaces;
using Shared.Application.Models;

namespace Shared.Application.Decorators;

/// <summary>
/// Validates the command/query with DataAnnotations (including <see cref="IValidatableObject"/>) before
/// running the handler. Commands get a failed <see cref="Result"/>; queries throw <see cref="RequestValidationException"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class ValidationAttribute : Attribute, IDecoratorAttribute
{
    public Type? GetDecoratorType(Type handlerInterfaceDefinition)
    {
        if (handlerInterfaceDefinition == typeof(ICommandHandler<>))
            return typeof(ValidationDecorator<>);

        if (handlerInterfaceDefinition == typeof(ICommandHandler<,>))
            return typeof(ValidationDecorator<,>);

        if (handlerInterfaceDefinition == typeof(IQueryHandler<,>))
            return typeof(ValidationQueryDecorator<,>);

        return null;
    }

    internal static string? Validate(object instance)
    {
        var validationContext = new ValidationContext(instance);
        var validationResults = new List<ValidationResult>();
        bool isValid = Validator.TryValidateObject(instance, validationContext, validationResults, true);

        return isValid ? null : $"Validation failed: {string.Join(", ", validationResults.Select(e => e.ErrorMessage))}";
    }
}

public sealed class ValidationDecorator<TCommand> : ICommandHandler<TCommand>
    where TCommand : ICommand
{
    private readonly ICommandHandler<TCommand> _handler;

    public ValidationDecorator(ICommandHandler<TCommand> handler)
    {
        _handler = handler;
    }

    public async Task<Result> Handle(TCommand command)
    {
        var error = ValidationAttribute.Validate(command);
        if (error != null)
        {
            return Result.Fail(error);
        }

        return await _handler.Handle(command);
    }
}

public sealed class ValidationDecorator<TCommand, TResult> : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    private readonly ICommandHandler<TCommand, TResult> _handler;

    public ValidationDecorator(ICommandHandler<TCommand, TResult> handler)
    {
        _handler = handler;
    }

    public async Task<Result<TResult>> Handle(TCommand command)
    {
        var error = ValidationAttribute.Validate(command);
        if (error != null)
        {
            return Result<TResult>.Fail(error);
        }

        return await _handler.Handle(command);
    }
}

public sealed class ValidationQueryDecorator<TQuery, TResult> : IQueryHandler<TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    private readonly IQueryHandler<TQuery, TResult> _handler;

    public ValidationQueryDecorator(IQueryHandler<TQuery, TResult> handler)
    {
        _handler = handler;
    }

    public async Task<TResult> Handle(TQuery query)
    {
        var error = ValidationAttribute.Validate(query);
        if (error != null)
        {
            throw new RequestValidationException(error);
        }

        return await _handler.Handle(query);
    }
}
