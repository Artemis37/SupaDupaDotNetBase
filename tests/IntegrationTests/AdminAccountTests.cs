using System.Net;
using Identity.Api.Security;
using Identity.Application.Dtos;
using Identity.Domain.Enums;
using IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace IntegrationTests;

[TestFixture]
public class AdminAccountTests
{
    private const string Url = "api/admin-accounts";
    private const string NewPassword = "N3w!Passw0rd";

    private TestPlatform _platform;
    private ApiClient _lab;

    [SetUp]
    public void SetUp()
    {
        _platform = new TestPlatform();
        _lab = Lab(TestPlatform.LabPassword);
    }

    [TearDown]
    public async Task TearDown() => await _platform.DisposeAsync();

    [Test]
    public async Task An_admin_made_without_a_login_can_do_what_an_admin_can()
    {
        await CreateAsync("Second-Admin");

        var login = await LoginAsync("second-admin", TestPlatform.Password);
        Assert.That(login.Data.Role, Is.EqualTo(AccountRole.Admin));

        var sync = await _platform.SyncService(login.Data.Token).GetAsync<object>("api/sync");
        Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.OK), sync.Message);
    }

    [Test]
    public async Task The_list_has_the_admin_from_the_settings_and_then_the_admin_accounts()
    {
        await _platform.RegisterAsync(AccountRole.Agency);
        var second = await CreateAsync("second-admin");
        var first = await CreateAsync("first-admin");

        var list = await _lab.GetAsync<List<AdminAccountDto>>(Url);

        Assert.That(list.Data.Select(a => (a.Id, a.Username)), Is.EqualTo(new (int?, string)[]
        {
            (null, TestPlatform.AdminUsername), (first, "first-admin"), (second, "second-admin")
        }));
    }

    [Test]
    public async Task The_list_has_no_admin_from_the_settings_when_it_can_not_log_in()
    {
        await using var api = _platform.IdentityApi.WithWebHostBuilder(builder => builder.UseSetting("Admin:Password", ""));
        var http = api.CreateClient();
        http.DefaultRequestHeaders.Add(RequireLabPasswordAttribute.HeaderName, TestPlatform.LabPassword);

        var list = await new ApiClient(http).GetAsync<List<AdminAccountDto>>(Url);

        Assert.That(list.Data, Is.Empty);
    }

    [Test]
    public async Task An_update_without_a_password_keeps_the_old_one()
    {
        var id = await CreateAsync("second-admin");

        var update = await _lab.PutAsync<object>($"{Url}/{id}", new { username = "renamed-admin" });

        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK), update.Message);
        Assert.That((await LoginAsync("renamed-admin", TestPlatform.Password)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await LoginAsync("second-admin", TestPlatform.Password)).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task An_update_can_change_the_password()
    {
        var id = await CreateAsync("second-admin");

        var update = await _lab.PutAsync<object>($"{Url}/{id}", new { username = "second-admin", password = NewPassword });

        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK), update.Message);
        Assert.That((await LoginAsync("second-admin", NewPassword)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await LoginAsync("second-admin", TestPlatform.Password)).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task A_username_and_password_only_have_to_be_there()
    {
        var create = await _lab.PostAsync<int>(Url, new { username = "a", password = "1" });
        Assert.That(create.StatusCode, Is.EqualTo(HttpStatusCode.OK), create.Message);
        Assert.That((await LoginAsync("a", "1")).StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var update = await _lab.PutAsync<object>($"{Url}/{create.Data}", new { username = "b", password = "2" });
        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK), update.Message);
        Assert.That((await LoginAsync("b", "2")).StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var noUsername = await _lab.PostAsync<int>(Url, new { username = "", password = "1" });
        var noPassword = await _lab.PostAsync<int>(Url, new { username = "c", password = "" });
        Assert.That(noUsername.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(noPassword.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task A_deleted_admin_can_not_log_in()
    {
        var id = await CreateAsync("second-admin");

        var delete = await _lab.DeleteAsync<object>($"{Url}/{id}");

        Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.OK), delete.Message);
        Assert.That((await LoginAsync("second-admin", TestPlatform.Password)).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Other_accounts_can_not_be_changed_here()
    {
        var agency = await _platform.RegisterAsync(AccountRole.Agency);

        var update = await _lab.PutAsync<object>($"{Url}/{agency.AccountId}", new { username = "taken-over", password = NewPassword });
        var delete = await _lab.DeleteAsync<object>($"{Url}/{agency.AccountId}");

        Assert.That(update.Message, Is.EqualTo("Admin account not found"));
        Assert.That(delete.Message, Is.EqualTo("Admin account not found"));
        Assert.That((await LoginAsync(agency.Username, TestPlatform.Password)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_taken_username_is_refused()
    {
        var agency = await _platform.RegisterAsync(AccountRole.Agency);
        var id = await CreateAsync("second-admin");

        foreach (var username in new[] { agency.Username, TestPlatform.AdminUsername.ToUpperInvariant() })
        {
            var create = await _lab.PostAsync<int>(Url, new { username, password = TestPlatform.Password });
            var update = await _lab.PutAsync<object>($"{Url}/{id}", new { username });

            Assert.That(create.Message, Is.EqualTo("Username is already taken"), username);
            Assert.That(update.Message, Is.EqualTo("Username is already taken"), username);
        }
    }

    [TestCase(null)]
    [TestCase("wrong")]
    public async Task Without_the_Lab_password_everything_is_refused(string? password)
    {
        var id = await CreateAsync("second-admin");

        await AssertAllRefusedAsync(Lab(password), id, "The Lab password is wrong.");

        Assert.That((await LoginAsync("second-admin", TestPlatform.Password)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_service_without_a_Lab_password_refuses_everything()
    {
        await using var api = _platform.IdentityApi.WithWebHostBuilder(builder => builder.UseSetting(RequireLabPasswordAttribute.SettingName, ""));

        await AssertAllRefusedAsync(new ApiClient(api.CreateClient()), 1, "This service has no Lab password in its settings.");
    }

    private static async Task AssertAllRefusedAsync(ApiClient client, int id, string message)
    {
        var body = new { username = "sneaky-admin", password = NewPassword };
        var answers = new[]
        {
            await client.GetAsync<object>(Url),
            await client.PostAsync<object>(Url, body),
            await client.PutAsync<object>($"{Url}/{id}", body),
            await client.DeleteAsync<object>($"{Url}/{id}")
        };

        Assert.That(answers.Select(a => a.StatusCode), Is.All.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(answers.Select(a => a.Message), Is.All.EqualTo(message));
    }

    private ApiClient Lab(string? password)
    {
        var http = _platform.IdentityApi.CreateClient();
        if (password != null) http.DefaultRequestHeaders.Add(RequireLabPasswordAttribute.HeaderName, password);
        return new ApiClient(http);
    }

    private async Task<int> CreateAsync(string username)
    {
        var create = await _lab.PostAsync<int>(Url, new { username, password = TestPlatform.Password });
        Assert.That(create.StatusCode, Is.EqualTo(HttpStatusCode.OK), create.Message);
        return create.Data;
    }

    private Task<ApiResult<LoginResponse>> LoginAsync(string username, string password) =>
        _platform.Identity().PostAsync<LoginResponse>("api/auth/login", new { username, password });
}
