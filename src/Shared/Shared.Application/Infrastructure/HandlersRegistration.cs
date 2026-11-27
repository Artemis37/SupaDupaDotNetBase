using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Interfaces;

namespace Shared.Application.Infrastructure;

/// <summary>
/// Scans an assembly for command/query handlers and registers each one wrapped in the decorators
/// declared by its <see cref="IDecoratorAttribute"/> attributes. The first attribute is the outermost decorator.
/// </summary>
public static class HandlersRegistration
{
    private static readonly Type[] HandlerInterfaceDefinitions =
    {
        typeof(ICommandHandler<>),
        typeof(ICommandHandler<,>),
        typeof(IQueryHandler<,>)
    };

    public static void Register(IServiceCollection services, Assembly assembly)
    {
        List<Type> handlerTypes = assembly.GetTypes()
            .Where(x => !x.IsAbstract && !x.IsGenericTypeDefinition)
            .Where(x => x.Name.EndsWith("Handler"))
            .Where(x => x.GetInterfaces().Any(IsHandlerInterface))
            .ToList();

        foreach (Type type in handlerTypes)
        {
            AddHandler(services, type);
        }
    }

    private static void AddHandler(IServiceCollection services, Type type)
    {
        Type interfaceType = type.GetInterfaces().Single(IsHandlerInterface);
        Type interfaceDefinition = interfaceType.GetGenericTypeDefinition();

        List<Type> decorators = type.GetCustomAttributes(false)
            .OfType<IDecoratorAttribute>()
            .Select(attribute => attribute.GetDecoratorType(interfaceDefinition)
                ?? throw new InvalidOperationException(
                    $"{attribute.GetType().Name} cannot decorate {type.Name} ({interfaceDefinition.Name})"))
            .ToList();

        List<Type> pipeline = decorators
            .Concat(new[] { type })
            .Reverse()
            .ToList();

        Func<IServiceProvider, object> factory = BuildPipeline(pipeline, interfaceType);

        services.AddTransient(interfaceType, factory);
    }

    private static Func<IServiceProvider, object> BuildPipeline(List<Type> pipeline, Type interfaceType)
    {
        List<ConstructorInfo> constructorInfos = pipeline
            .Select(x =>
            {
                Type type = x.IsGenericTypeDefinition ? x.MakeGenericType(interfaceType.GenericTypeArguments) : x;
                return type.GetConstructors().Single();
            })
            .ToList();

        return provider =>
        {
            object? current = null;

            foreach (ConstructorInfo ctor in constructorInfos)
            {
                object?[] parameters = ctor.GetParameters()
                    .Select(parameter => GetParameter(parameter, current, provider))
                    .ToArray();
                current = ctor.Invoke(parameters);
            }

            return current ?? throw new InvalidOperationException($"Empty handler pipeline for {interfaceType}");
        };
    }

    private static object? GetParameter(ParameterInfo parameterInfo, object? current, IServiceProvider provider)
    {
        Type parameterType = parameterInfo.ParameterType;

        if (IsHandlerInterface(parameterType))
            return current;

        return provider.GetService(parameterType)
            ?? throw new ArgumentException($"Type {parameterType} not found in DI container");
    }

    private static bool IsHandlerInterface(Type type)
    {
        return type.IsGenericType && HandlerInterfaceDefinitions.Contains(type.GetGenericTypeDefinition());
    }
}
