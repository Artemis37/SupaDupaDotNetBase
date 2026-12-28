using LoadTest.Api.Services;
using Shared.Web.Extensions;
using Shared.Web.Security;

const string ServiceTitle = "Load test API";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(ServiceTitle);
builder.Services.AddOptions<LoadTestOptions>().BindConfiguration(LoadTestOptions.SectionName);
builder.Services.AddSingleton<ControlLock>();
builder.Services.AddSingleton<LoadTestStore>();
builder.Services.AddSingleton<DockerCli>();
builder.Services.AddSingleton<IStacks, ComposeStacks>();
builder.Services.AddSingleton<ModeSwitch>();
builder.Services.AddSingleton<ApiProbe>();
builder.Services.AddHttpClient(ApiProbe.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(3));
builder.Services.AddSingleton<ILoadGenerator, K6Container>();
builder.Services.AddSingleton<LoadTestRunner>();
builder.Services.AddHostedService<LoadTestMonitor>();
builder.Services.AddSingleton<SyncCheck>();
builder.Services.AddHttpClient(SyncCheck.HttpClientName, (sp, client) =>
{
    client.BaseAddress = new Uri(sp.GetRequiredService<IConfiguration>()["Services:Sync:BaseUrl"]!);
    client.Timeout = TimeSpan.FromSeconds(5);
}).AddHttpMessageHandler<ServiceTokenHandler>();

var app = builder.Build();

app.UseServiceDefaults(ServiceTitle);

app.Run();
