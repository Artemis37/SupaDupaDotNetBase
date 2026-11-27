using Manufacturer.Application.Extensions;
using Manufacturer.Infrastructure.Extensions;
using Shared.Web.Extensions;

const string ServiceTitle = "Manufacturer API";

var builder = WebApplication.CreateBuilder(args);

// TODO: configure logging standard, can be done with Serilog, OpenTelemetry, etc.
// Export to other logging databases like Loki

builder.AddServiceDefaults(ServiceTitle);
builder.Services.AddManufacturerApplication();
builder.Services.AddManufacturerInfrastructure();

var app = builder.Build();

await app.Services.InitializeManufacturerDatabaseAsync();

app.UseServiceDefaults(ServiceTitle);

app.Run();
