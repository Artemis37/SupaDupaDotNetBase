using Manufacturer.Application.Extensions;
using Manufacturer.Infrastructure.Extensions;
using Shared.Web.Extensions;

const string ServiceTitle = "Manufacturer API";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(ServiceTitle);
builder.Services.AddManufacturerApplication();
builder.Services.AddManufacturerInfrastructure();

var app = builder.Build();

app.UseServiceDefaults(ServiceTitle);

app.Run();
