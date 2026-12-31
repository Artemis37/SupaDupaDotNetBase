using System.Net;
using Agency.Application.Ports;
using Agency.Infrastructure.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using IdentityDtos = Identity.Application.Dtos;
using IdentityRole = Identity.Domain.Enums.AccountRole;
using MfrDtos = Manufacturer.Application.Dtos;
using MfrVehicleType = Manufacturer.Domain.Enums.VehicleType;

namespace IntegrationTests.Infrastructure;

/// <summary>
/// Runs every service in memory, each with its own SQLite in-memory
/// database(s) (two shards for Agency). Agency's Manufacturer HTTP client talks to the in-memory
/// Manufacturer service; <see cref="ManufacturerOutage"/> simulates it being down.
/// </summary>
public sealed class TestPlatform : IAsyncDisposable
{
    public const string Password = "Str0ng!Passw0rd";
    public const string AdminUsername = "admin";
    public const string WipePassword = "Wipe-Test-1";
    public const string LabPassword = "Lab-Test-1";
    public static readonly string[] AgencyShardNames = { "agency-shard-1", "agency-shard-2" };

    private static long _vinCounter = Random.Shared.NextInt64(10_000_000_000, 90_000_000_000);

    private readonly List<SqliteConnection> _keepAliveConnections = new();
    private readonly Dictionary<string, string> _common;
    private readonly string _loadTestData = Path.Combine(Path.GetTempPath(), $"load-tests-{Guid.NewGuid():N}");

    /// <param name="syncInterval">Pause between scheduled syncs. The default keeps the job quiet during a test.</param>
    public TestPlatform(string syncInterval = "01:00:00")
    {
        var common = _common = new Dictionary<string, string>
        {
            ["Jwt:SecretKey"] = "IntegrationTestsSigningKey-MustBeAtLeast32Characters!",
            ["Jwt:Issuer"] = "SupaDupaTests",
            ["Jwt:Audience"] = "SupaDupaTestsApi",
            ["Jwt:ExpirationMinutes"] = "60",
            ["Cors:AllowedOrigins:0"] = "*",
            ["RateLimiting:Enabled"] = "false",
            ["WipePassword"] = WipePassword
        };

        IdentityApi = new ServiceFactory<Identity.Api.Controllers.AuthController>(With(common, new()
        {
            ["ConnectionStrings:Identity"] = CreateDatabase("identity"),
            ["Admin:Username"] = AdminUsername,
            ["Admin:Password"] = Password,
            ["LabPassword"] = LabPassword
        }), TestSchema.CreateIdentityAsync);

        ManufacturerApi = new ServiceFactory<Manufacturer.Api.Controllers.CatalogController>(With(common, new()
        {
            ["ConnectionStrings:Manufacturer"] = CreateDatabase("manufacturer")
        }), TestSchema.CreateManufacturerAsync);

        var agencySettings = new Dictionary<string, string>
        {
            ["Services:Manufacturer:BaseUrl"] = "http://manufacturer.test",
            ["Sharding:VirtualNodesPerShard"] = "150"
        };
        for (int i = 0; i < AgencyShardNames.Length; i++)
        {
            agencySettings[$"Sharding:Shards:{i}:Name"] = AgencyShardNames[i];
            agencySettings[$"Sharding:Shards:{i}:ConnectionString"] = CreateDatabase(AgencyShardNames[i]);
        }

        AgencyApi = new ServiceFactory<Agency.Api.Controllers.ImportsController>(With(common, agencySettings), TestSchema.CreateAgencyShardsAsync, services =>
        {
            // Route Agency -> Manufacturer calls to the in-memory Manufacturer service.
            services.AddHttpClient<IManufacturerClient, ManufacturerClient>()
                .ConfigurePrimaryHttpMessageHandler(() =>
                    new OutageSimulatingHandler(ManufacturerOutage, ManufacturerApi.Server.CreateHandler()));
        });

        PaymentApi = new ServiceFactory<Payment.Api.Controllers.PaymentsController>(With(common, new()
        {
            ["ConnectionStrings:Payment"] = CreateDatabase("payment"),
            ["Payment:SlowSeconds"] = "1",
            ["Payment:HangSeconds"] = "4"
        }), TestSchema.CreatePaymentAsync);

        SalesApi = new ServiceFactory<Sales.Api.Controllers.OrdersController>(With(common, new()
        {
            ["ConnectionStrings:Sales"] = CreateDatabase("sales"),
            ["Services:Agency:BaseUrl"] = "http://agency.test",
            ["Services:Payment:BaseUrl"] = "http://payment.test",
            ["Services:Payment:TimeoutSeconds"] = "2"
        }), TestSchema.CreateSalesAsync, services =>
        {
            services.AddHttpClient<Sales.Api.Services.AgencyClient>()
                .ConfigurePrimaryHttpMessageHandler(() => AgencyApi.Server.CreateHandler());
            services.AddHttpClient<Sales.Api.Services.PaymentClient>()
                .ConfigurePrimaryHttpMessageHandler(() => PaymentApi.Server.CreateHandler());
        });

        SyncApi = new ServiceFactory<Sync.Api.Controllers.SyncController>(With(common, new()
        {
            ["ConnectionStrings:Sync"] = CreateDatabase("sync"),
            ["Services:Manufacturer:BaseUrl"] = "http://manufacturer.test",
            ["Sync:Interval"] = syncInterval,
            ["Sync:BatchSize"] = "2"
        }), TestSchema.CreateSyncAsync, services =>
        {
            services.AddHttpClient<Sync.Api.Services.ManufacturerClient>()
                .ConfigurePrimaryHttpMessageHandler(() =>
                    new OutageSimulatingHandler(ManufacturerOutage, ManufacturerApi.Server.CreateHandler()));
        });

        LoadTestApi = CreateLoadTestApi();
    }

    public ServiceFactory<Identity.Api.Controllers.AuthController> IdentityApi { get; }
    public ServiceFactory<Manufacturer.Api.Controllers.CatalogController> ManufacturerApi { get; }
    public ServiceFactory<Agency.Api.Controllers.ImportsController> AgencyApi { get; }
    public ServiceFactory<Sync.Api.Controllers.SyncController> SyncApi { get; }
    public ServiceFactory<Payment.Api.Controllers.PaymentsController> PaymentApi { get; }
    public ServiceFactory<Sales.Api.Controllers.OrdersController> SalesApi { get; }
    public ServiceFactory<LoadTest.Api.Controllers.LoadTestsController> LoadTestApi { get; private set; }
    public ManufacturerOutage ManufacturerOutage { get; } = new();
    public FakeStacks Stacks { get; } = new();
    public string LoadTestData => _loadTestData;
    public FakeLoadGenerator LoadGenerator { get; } = new();

    public ApiClient Identity(string? token = null) => new(IdentityApi.CreateClient(), token);
    public ApiClient Manufacturer(string? token = null) => new(ManufacturerApi.CreateClient(), token);
    public ApiClient Agency(string? token = null) => new(AgencyApi.CreateClient(), token);

    public ApiClient SyncService(string? token = null) => new(SyncApi.CreateClient(), token);

    public ApiClient Payments(string? token = null) => new(PaymentApi.CreateClient(), token);

    public ApiClient Sales(string? token = null) => new(SalesApi.CreateClient(), token);

    public ApiClient LoadTests(string? token = null) => new(LoadTestApi.CreateClient(), token);

    /// <summary>Stops the LoadTest service and starts it again on the same data.</summary>
    public async Task RestartLoadTestApiAsync()
    {
        await LoadTestApi.DisposeAsync();
        LoadTestApi = CreateLoadTestApi();
    }

    private ServiceFactory<LoadTest.Api.Controllers.LoadTestsController> CreateLoadTestApi()
    {
        var settings = new Dictionary<string, string>
        {
            ["LoadTest:DataPath"] = _loadTestData,
            ["LoadTest:MonitorInterval"] = "00:00:00.050",
            ["LoadTest:AnswerWait"] = "00:00:00",
            ["LoadTest:StopWait"] = "00:00:00.200",
            ["Services:Sync:BaseUrl"] = "http://sync.test"
        };
        foreach (var api in LoadTest.Api.Services.StackService.Apis)
        {
            settings[$"Services:{api.DisplayName}:BaseUrl"] = $"http://{api.Name}.test";
        }

        return new(With(_common, settings), _ => Task.CompletedTask, services =>
        {
            services.AddSingleton<LoadTest.Api.Services.IStacks>(Stacks);
            services.AddSingleton<LoadTest.Api.Services.ILoadGenerator>(LoadGenerator);
            services.AddHttpClient(LoadTest.Api.Services.ApiProbe.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => new SilentApiHandler(Stacks));
            services.AddHttpClient(LoadTest.Api.Services.SyncCheck.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => SyncApi.Server.CreateHandler());
        });
    }

    public static string UniqueName(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..Math.Min(prefix.Length + 17, 50)];

    /// <summary>A valid, unique 17-character VIN.</summary>
    public static string UniqueVin() => $"TST{Interlocked.Increment(ref _vinCounter):D14}";

    public async Task<TestAccount> RegisterAsync(IdentityRole role)
    {
        var username = UniqueName(role.ToString().ToLowerInvariant());

        var register = await Identity().PostAsync<IdentityDtos.RegisterResponse>("api/auth/register", new
        {
            username,
            password = Password,
            confirmPassword = Password,
            role
        });
        Assert.That(register.StatusCode, Is.EqualTo(HttpStatusCode.OK), register.Message);

        var login = await Identity().PostAsync<IdentityDtos.LoginResponse>("api/auth/login", new { username, password = Password });
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK), login.Message);

        return new TestAccount(username, login.Data.Token, register.Data.TenantId, register.Data.AccountId);
    }

    public async Task<string> LoginAsAdminAsync()
    {
        var login = await Identity().PostAsync<IdentityDtos.LoginResponse>("api/auth/login", new { username = AdminUsername, password = Password });
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK), login.Message);

        return login.Data.Token;
    }

    /// <summary>Registers a manufacturer account and creates its profile.</summary>
    public async Task<TestAccount> CreateManufacturerAsync(string? name = null)
    {
        var account = await RegisterAsync(IdentityRole.Manufacturer);

        var profile = await Manufacturer(account.Token).PostAsync<object>("api/manufacturers", new { name = name ?? UniqueName("Acme"), country = "JP" });
        Assert.That(profile.StatusCode, Is.EqualTo(HttpStatusCode.OK), profile.Message);

        return account;
    }

    /// <summary>Registers an agency account and creates its profile.</summary>
    public async Task<TestAccount> CreateAgencyAsync(string? name = null)
    {
        var account = await RegisterAsync(IdentityRole.Agency);

        var profile = await Agency(account.Token).PostAsync<object>("api/agencies", new { name = name ?? UniqueName("Agency"), address = "1 Main Street" });
        Assert.That(profile.StatusCode, Is.EqualTo(HttpStatusCode.OK), profile.Message);

        return account;
    }

    /// <summary>Creates a model with one variant and <paramref name="vehicleCount"/> available vehicles.</summary>
    public async Task<TestStock> AddStockAsync(TestAccount manufacturer, int vehicleCount, decimal price = 25_000m, string? modelName = null)
    {
        var client = Manufacturer(manufacturer.Token);

        var model = await client.PostAsync<int>("api/models", new { name = modelName ?? UniqueName("Model"), type = MfrVehicleType.Car });
        Assert.That(model.StatusCode, Is.EqualTo(HttpStatusCode.OK), model.Message);

        var variant = await client.PostAsync<int>($"api/models/{model.Data}/variants", new MfrDtos.CreateVehicleVariantRequest
        {
            Name = UniqueName("Variant"),
            Price = price
        });
        Assert.That(variant.StatusCode, Is.EqualTo(HttpStatusCode.OK), variant.Message);

        var vehicleIds = new List<int>();
        for (int i = 0; i < vehicleCount; i++)
        {
            var vehicle = await client.PostAsync<int>("api/vehicles", new { variantId = variant.Data, vin = UniqueVin(), color = "Red" });
            Assert.That(vehicle.StatusCode, Is.EqualTo(HttpStatusCode.OK), vehicle.Message);
            vehicleIds.Add(vehicle.Data);
        }

        return new TestStock(model.Data, variant.Data, price, vehicleIds);
    }

    /// <summary>Available units of a variant, as reported by the Manufacturer service.</summary>
    public async Task<int> GetAvailableCountAsync(TestAccount manufacturer, int variantId)
    {
        var models = await Manufacturer(manufacturer.Token).GetAsync<List<MfrDtos.VehicleModelDto>>("api/models");
        Assert.That(models.StatusCode, Is.EqualTo(HttpStatusCode.OK), models.Message);

        return models.Data.SelectMany(m => m.Variants).Single(v => v.Id == variantId).AvailableCount;
    }

    public async ValueTask DisposeAsync()
    {
        await LoadTestApi.DisposeAsync();
        await SalesApi.DisposeAsync();
        await PaymentApi.DisposeAsync();
        await SyncApi.DisposeAsync();
        await AgencyApi.DisposeAsync();
        await ManufacturerApi.DisposeAsync();
        await IdentityApi.DisposeAsync();

        foreach (var connection in _keepAliveConnections)
        {
            await connection.DisposeAsync();
        }

        if (Directory.Exists(_loadTestData))
        {
            Directory.Delete(_loadTestData, recursive: true);
        }
    }

    /// <summary>
    /// Creates a named shared in-memory SQLite database. It lives as long as one connection is open,
    /// so a keep-alive connection is held until the platform is disposed.
    /// </summary>
    private string CreateDatabase(string name)
    {
        var connectionString = $"Data Source={name}-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var keepAlive = new SqliteConnection(connectionString);
        keepAlive.Open();
        _keepAliveConnections.Add(keepAlive);
        return connectionString;
    }

    private static Dictionary<string, string> With(Dictionary<string, string> common, Dictionary<string, string> specific)
    {
        var result = new Dictionary<string, string>(common);
        foreach (var (key, value) in specific)
        {
            result[key] = value;
        }

        return result;
    }
}

public sealed record TestAccount(string Username, string Token, Guid TenantId, int AccountId);

public sealed record TestStock(int ModelId, int VariantId, decimal Price, List<int> VehicleIds);

public sealed class ManufacturerOutage
{
    public volatile bool IsDown;
}

/// <summary>Throws like a refused connection while the outage is active.</summary>
public sealed class OutageSimulatingHandler : DelegatingHandler
{
    private readonly ManufacturerOutage _outage;

    public OutageSimulatingHandler(ManufacturerOutage outage, HttpMessageHandler innerHandler) : base(innerHandler)
    {
        _outage = outage;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (_outage.IsDown)
        {
            throw new HttpRequestException("Connection refused (simulated Manufacturer outage)");
        }

        return base.SendAsync(request, cancellationToken);
    }
}
