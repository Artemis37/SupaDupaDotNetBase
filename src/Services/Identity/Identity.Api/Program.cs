using Identity.Application.Extensions;
using Identity.Infrastructure.Extensions;
using Shared.Web.Extensions;

const string ServiceTitle = "Identity API";

var builder = WebApplication.CreateBuilder(args);

// TODO: configure logging standard, can be done with Serilog, OpenTelemetry, etc.
// Export to other logging databases like Loki

builder.AddServiceDefaults(ServiceTitle);
builder.Services.AddIdentityApplication();
builder.Services.AddIdentityInfrastructure();

var app = builder.Build();

await app.Services.InitializeIdentityDatabaseAsync();

app.UseServiceDefaults(ServiceTitle);

app.Run();
