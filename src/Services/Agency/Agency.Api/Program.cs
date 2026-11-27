using Agency.Application.Extensions;
using Agency.Infrastructure.Extensions;
using Shared.Web.Extensions;
using Shared.Web.Security;

const string ServiceTitle = "Agency API";

var builder = WebApplication.CreateBuilder(args);

// TODO: configure logging standard, can be done with Serilog, OpenTelemetry, etc.
// Export to other logging databases like Loki

builder.AddServiceDefaults(ServiceTitle);
builder.Services.AddAgencyApplication();
builder.Services.AddAgencyInfrastructure();
builder.Services.AddManufacturerClient()
    .AddHttpMessageHandler<ForwardAuthorizationHandler>();

var app = builder.Build();

await app.Services.InitializeAgencyDatabasesAsync();

app.UseServiceDefaults(ServiceTitle);

app.Run();
