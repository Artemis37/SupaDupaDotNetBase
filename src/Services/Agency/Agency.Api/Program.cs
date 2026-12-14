using Agency.Application.Extensions;
using Agency.Infrastructure.Extensions;
using Shared.Web.Extensions;
using Shared.Web.Security;

const string ServiceTitle = "Agency API";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(ServiceTitle);
builder.Services.AddAgencyApplication();
builder.Services.AddAgencyInfrastructure();
builder.Services.AddManufacturerClient()
    .AddHttpMessageHandler<ForwardAuthorizationHandler>();

var app = builder.Build();

app.UseServiceDefaults(ServiceTitle);

app.Run();
