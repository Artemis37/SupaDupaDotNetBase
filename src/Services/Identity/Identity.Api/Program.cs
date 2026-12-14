using Identity.Application.Extensions;
using Identity.Infrastructure.Extensions;
using Shared.Web.Extensions;

const string ServiceTitle = "Identity API";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(ServiceTitle);
builder.Services.AddIdentityApplication();
builder.Services.AddIdentityInfrastructure();

var app = builder.Build();

app.UseServiceDefaults(ServiceTitle);

app.Run();
