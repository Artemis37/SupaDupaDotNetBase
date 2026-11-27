namespace Shared.Application.Interfaces;

/// <summary>
/// Marks an attribute that wraps a handler with a decorator.
/// </summary>
public interface IDecoratorAttribute
{
    /// <summary>
    /// Returns the open generic decorator type to use for the given open generic handler interface
    /// (<c>ICommandHandler&lt;&gt;</c>, <c>ICommandHandler&lt;,&gt;</c> or <c>IQueryHandler&lt;,&gt;</c>),
    /// or <c>null</c> when this decorator does not apply to that kind of handler.
    /// </summary>
    Type? GetDecoratorType(Type handlerInterfaceDefinition);
}
