using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Interfaces;
using Shared.Application.Models;

namespace Shared.Application.Infrastructure;

/// <summary>
/// Dispatches commands and queries to their (decorated) handlers.
/// Registered as scoped so handlers share the request's scoped services (DbContext, current user).
/// </summary>
public sealed class Messages
{
    private readonly IServiceProvider _provider;

    public Messages(IServiceProvider provider)
    {
        _provider = provider;
    }

    public Task<Result> Dispatch(ICommand command)
    {
        Type handlerType = typeof(ICommandHandler<>).MakeGenericType(command.GetType());
        return Invoke<Task<Result>>(handlerType, command);
    }

    public Task<Result<TResult>> Dispatch<TResult>(ICommand<TResult> command)
    {
        Type handlerType = typeof(ICommandHandler<,>).MakeGenericType(command.GetType(), typeof(TResult));
        return Invoke<Task<Result<TResult>>>(handlerType, command);
    }

    public Task<TResult> Dispatch<TResult>(IQuery<TResult> query)
    {
        Type handlerType = typeof(IQueryHandler<,>).MakeGenericType(query.GetType(), typeof(TResult));
        return Invoke<Task<TResult>>(handlerType, query);
    }

    private TTask Invoke<TTask>(Type handlerType, object message)
    {
        object handler = _provider.GetService(handlerType)
            ?? throw new InvalidOperationException($"No handler registered for {message.GetType().Name}");

        MethodInfo handle = handlerType.GetMethod("Handle")
            ?? throw new InvalidOperationException($"{handlerType} has no Handle method");

        try
        {
            return (TTask)handle.Invoke(handler, new[] { message })!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }
}
