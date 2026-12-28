using Payment.Api.Data;
using Payment.Api.Services;
using Shared.Infrastructure.Extensions;
using Shared.Web.Extensions;

const string ServiceTitle = "Payment API";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(ServiceTitle);
builder.Services.AddServiceDbContext<PaymentDbContext>("Payment");
builder.Services.AddSingleton<PaymentBehavior>();

var app = builder.Build();

app.UseServiceDefaults(ServiceTitle);

app.Run();
