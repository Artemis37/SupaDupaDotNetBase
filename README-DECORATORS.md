# Command/Query Pipeline with Decorators

Every service (Identity, Manufacturer, Agency) uses the same CQRS pipeline from `src/Shared/Shared.Application`:
commands and queries are dispatched through `Messages`, and cross-cutting concerns are added to a handler with attributes.

```
Controller → Messages → [Logging] → [Validation] → [Audit] → Handler → Repository → DbContext
```

## Building blocks

| Type | Purpose |
|------|---------|
| `ICommand` / `ICommandHandler<TCommand>` | Write that returns `Result` (success or error message). |
| `ICommand<TResult>` / `ICommandHandler<TCommand, TResult>` | Write that returns `Result<TResult>`, e.g. the id of the created entity. |
| `IQuery<TResult>` / `IQueryHandler<TQuery, TResult>` | Read that returns `TResult`. |
| `Messages` | Scoped dispatcher: `Dispatch(command)`, `Dispatch(commandWithResult)`, `Dispatch(query)`. |
| `IDecoratorAttribute` | An attribute that says which decorator wraps which kind of handler. |
| `services.AddMessaging(assembly)` | Registers every `*Handler` in the assembly, wrapped in its decorators, plus `Messages`. |

Handlers are resolved from the request scope, so they share the request's `DbContext` and `ICurrentUser`.

## Available decorators (`Shared.Application.Decorators`)

| Attribute | Applies to | Does |
|-----------|-----------|------|
| `[Logging]` | commands, commands with result, queries | Logs start, success and failure. |
| `[Validation]` | commands, commands with result, queries | Runs DataAnnotations (including `IValidatableObject`). Commands get `Result.Fail("Validation failed: ...")`; queries throw `RequestValidationException` (HTTP 400). |
| `[Audit]` | commands, commands with result | Logs which account/tenant ran the command and the outcome (uses `ICurrentUser`). |

Saving is explicit: handlers call `SaveChangesAsync()` on a repository (all repositories of a request share one DbContext, so one call saves everything).

## Order

The first attribute is the outermost decorator:

```csharp
[Logging]     // 1st (outermost)
[Validation]  // 2nd
[Audit]       // 3rd
public class CreateBuyRequestCommandHandler : ICommandHandler<CreateBuyRequestCommand, BuyRequestDto>
{
    // runs last (innermost)
}
```

## Adding a command

```csharp
public class CreateVehicleModelCommand : ICommand<int>
{
    [Required, StringLength(100, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [EnumDataType(typeof(VehicleType))]
    public VehicleType Type { get; set; }
}

[Logging]
[Validation]
public class CreateVehicleModelCommandHandler : ICommandHandler<CreateVehicleModelCommand, int>
{
    private readonly IVehicleModelRepository _modelRepository;
    private readonly ICurrentUser _currentUser;

    public CreateVehicleModelCommandHandler(IVehicleModelRepository modelRepository, ICurrentUser currentUser)
    {
        _modelRepository = modelRepository;
        _currentUser = currentUser;
    }

    public async Task<Result<int>> Handle(CreateVehicleModelCommand command)
    {
        var model = new VehicleModel { ManufacturerId = _currentUser.TenantId!.Value, Name = command.Name, Type = command.Type };

        await _modelRepository.AddAsync(model);
        await _modelRepository.SaveChangesAsync();

        return Result<int>.Ok(model.Id);
    }
}
```

In the controller (derive from `Shared.Web.Controllers.ApiControllerBase`):

```csharp
[HttpPost]
public async Task<IActionResult> Create([FromBody] CreateVehicleModelCommand command)
{
    var result = await Messages.Dispatch(command);
    return FromResult(result, "Model created successfully"); // 200 with data, or 400 with the error
}
```

## Adding a query

```csharp
public class GetVehiclesQuery : PagedQuery, IQuery<PagedResult<VehicleDto>> { ... }

[Logging]
[Validation]
public class GetVehiclesQueryHandler : IQueryHandler<GetVehiclesQuery, PagedResult<VehicleDto>> { ... }
```

```csharp
var result = await Messages.Dispatch(new GetVehiclesQuery { PageNumber = 1, PageSize = 10 });
return Success(result, "Vehicles retrieved successfully");
```

## Writing a decorator

1. Write the decorator(s). The handler being wrapped is passed in through the constructor; other parameters come from DI.

```csharp
public sealed class TimingDecorator<TCommand> : ICommandHandler<TCommand> where TCommand : ICommand
{
    private readonly ICommandHandler<TCommand> _handler;
    private readonly ILogger<TimingDecorator<TCommand>> _logger;

    public TimingDecorator(ICommandHandler<TCommand> handler, ILogger<TimingDecorator<TCommand>> logger)
    {
        _handler = handler;
        _logger = logger;
    }

    public async Task<Result> Handle(TCommand command)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = await _handler.Handle(command);
        _logger.LogInformation("{Command} took {Elapsed} ms", typeof(TCommand).Name, stopwatch.ElapsedMilliseconds);
        return result;
    }
}
```

2. Write the attribute. It maps each handler kind to an open generic decorator (return `null` for kinds it does not support;
   using it on such a handler fails at startup with a clear message).

```csharp
[AttributeUsage(AttributeTargets.Class)]
public sealed class TimingAttribute : Attribute, IDecoratorAttribute
{
    public Type? GetDecoratorType(Type handlerInterfaceDefinition) =>
        handlerInterfaceDefinition == typeof(ICommandHandler<>) ? typeof(TimingDecorator<>) : null;
}
```

3. Put `[Timing]` on handlers. No registration code is needed.

## Result pattern

```csharp
return Result.Ok();
return Result.Fail("Vehicle not found");

return Result<int>.Ok(model.Id);
return Result<int>.Fail("Model not found");
```

Business failures are returned as `Result.Fail` (HTTP 400). Exceptions are for unexpected problems and are mapped by
`GlobalExceptionMiddleware` (e.g. `ExternalServiceUnavailableException` → 503, `DbUpdateConcurrencyException` → 409).

## Troubleshooting

| Problem | Check |
|---------|-------|
| `No handler registered for X` | The handler class name ends with `Handler`, implements a handler interface, and its assembly is passed to `AddMessaging`. |
| `XAttribute cannot decorate YHandler` | The attribute's `GetDecoratorType` returned `null` for that handler kind (e.g. `[Audit]` on a query). |
| `Type Z not found in DI container` | A handler or decorator constructor parameter is not registered. |
