namespace Shared.Application.Interfaces;

/// <summary>
/// A write operation that only reports success or failure.
/// </summary>
public interface ICommand
{
}

/// <summary>
/// A write operation that returns a value on success (e.g. the id of a created entity).
/// </summary>
public interface ICommand<TResult>
{
}
