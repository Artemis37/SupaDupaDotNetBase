using Shared.Infrastructure.Extensions;
using Shared.Web.Extensions;
using Shared.Web.Http;
using Shared.Web.Security;
using Sync.Api.Data;
using Sync.Api.Services;

const string ServiceTitle = "Sync API";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(ServiceTitle);
builder.Services.AddServiceDbContext<SyncDbContext>("Sync");
builder.Services.AddOptions<SyncOptions>().BindConfiguration(SyncOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddScoped<VehicleSync>();
builder.Services.AddSingleton<SyncSwitch>();
builder.Services.AddHostedService<SyncJob>();
builder.Services.AddServiceClient<ManufacturerClient>("Manufacturer").AddHttpMessageHandler<ServiceTokenHandler>();

var app = builder.Build();

app.UseServiceDefaults(ServiceTitle);

app.Run();
