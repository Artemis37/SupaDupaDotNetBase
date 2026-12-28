using Sales.Api.Data;
using Sales.Api.Services;
using Shared.Infrastructure.Extensions;
using Shared.Web.Extensions;
using Shared.Web.Http;
using Shared.Web.Security;

const string ServiceTitle = "Sales API";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(ServiceTitle);
builder.Services.AddServiceDbContext<SalesDbContext>("Sales");
builder.Services.AddScoped<SaleProcess>();
builder.Services.AddServiceClient<AgencyClient>("Agency").AddHttpMessageHandler<ForwardAuthorizationHandler>();
builder.Services.AddServiceClient<PaymentClient>("Payment").AddHttpMessageHandler<ForwardAuthorizationHandler>();

var app = builder.Build();

app.UseServiceDefaults(ServiceTitle);

app.Run();
