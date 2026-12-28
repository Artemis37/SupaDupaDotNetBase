using System.IdentityModel.Tokens.Jwt;
using System.Net;
using Identity.Application.Dtos;
using Identity.Domain.Enums;
using IntegrationTests.Infrastructure;
using Shared.Application.Constants;
using MfrDtos = Manufacturer.Application.Dtos;
using SharedModels = Shared.Application.Models;

namespace IntegrationTests;

[TestFixture]
public class IdentityTests
{
    private TestPlatform _platform;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _platform = new TestPlatform();

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _platform.DisposeAsync();

    [Test]
    public async Task Register_and_login_issue_a_token_with_role_and_tenant()
    {
        var username = TestPlatform.UniqueName("Mixed-Case");

        var register = await _platform.Identity().PostAsync<RegisterResponse>("api/auth/register", new
        {
            username,
            password = TestPlatform.Password,
            confirmPassword = TestPlatform.Password,
            role = AccountRole.Agency
        });

        Assert.That(register.StatusCode, Is.EqualTo(HttpStatusCode.OK), register.Message);
        Assert.That(register.Data.TenantId, Is.Not.EqualTo(Guid.Empty));
        Assert.That(register.Data.Role, Is.EqualTo(AccountRole.Agency));
        Assert.That(register.Data.Username, Is.EqualTo(username.ToLowerInvariant()));

        // Usernames are case-insensitive.
        var login = await _platform.Identity().PostAsync<LoginResponse>("api/auth/login", new { username = username.ToUpperInvariant(), password = TestPlatform.Password });

        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK), login.Message);
        Assert.That(login.Data.TenantId, Is.EqualTo(register.Data.TenantId));
        Assert.That(login.Data.Role, Is.EqualTo(AccountRole.Agency));
        Assert.That(login.Data.ExpiresAt, Is.GreaterThan(DateTime.UtcNow));

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(login.Data.Token);
        Assert.That(jwt.Claims.Single(c => c.Type == "role").Value, Is.EqualTo("Agency"));
        Assert.That(jwt.Claims.Single(c => c.Type == "tenant_id").Value, Is.EqualTo(register.Data.TenantId.ToString()));
        Assert.That(jwt.Claims.Single(c => c.Type == "sub").Value, Is.EqualTo(register.Data.AccountId.ToString()));
    }

    [Test]
    public async Task Configured_admin_can_log_in()
    {
        var login = await _platform.Identity().PostAsync<LoginResponse>("api/auth/login", new { username = TestPlatform.AdminUsername, password = TestPlatform.Password });

        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK), login.Message);
        Assert.That(login.Data.Role.ToString(), Is.EqualTo("Admin"));

        var wrongPassword = await _platform.Identity().PostAsync<LoginResponse>("api/auth/login", new { username = TestPlatform.AdminUsername, password = "Wrong!Passw0rd" });
        Assert.That(wrongPassword.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Nobody_can_register_as_admin()
    {
        var register = await _platform.Identity().PostAsync<RegisterResponse>("api/auth/register", new
        {
            username = TestPlatform.UniqueName("sneaky"),
            password = TestPlatform.Password,
            confirmPassword = TestPlatform.Password,
            role = "Admin"
        });

        Assert.That(register.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Register_rejects_a_taken_username()
    {
        var account = await _platform.RegisterAsync(AccountRole.Manufacturer);

        var again = await _platform.Identity().PostAsync<object>("api/auth/register", new
        {
            username = account.Username.ToUpperInvariant(),
            password = TestPlatform.Password,
            confirmPassword = TestPlatform.Password,
            role = AccountRole.Manufacturer
        });

        Assert.That(again.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(again.Message, Is.EqualTo("Username is already taken"));
    }

    [Test]
    public async Task Register_rejects_a_weak_password()
    {
        var result = await _platform.Identity().PostAsync<object>("api/auth/register", new
        {
            username = TestPlatform.UniqueName("weak"),
            password = "password",
            confirmPassword = "password",
            role = AccountRole.Manufacturer
        });

        Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(result.ErrorCode, Is.EqualTo(ErrorCodes.VALIDATION_FAILED));
        Assert.That(result.Body!.ValidationErrors, Does.ContainKey("Password"));
    }

    [Test]
    public async Task Login_with_a_wrong_password_returns_401()
    {
        var account = await _platform.RegisterAsync(AccountRole.Manufacturer);

        var login = await _platform.Identity().PostAsync<LoginResponse>("api/auth/login", new { username = account.Username, password = "Wr0ng!Password" });

        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(login.ErrorCode, Is.EqualTo(ErrorCodes.AUTH_INVALID_CREDENTIALS));
    }

    [Test]
    public async Task Tokens_issued_by_identity_are_accepted_by_the_other_services()
    {
        var account = await _platform.RegisterAsync(AccountRole.Agency);

        var withToken = await _platform.Manufacturer(account.Token).GetAsync<SharedModels.PagedResult<MfrDtos.CatalogItemDto>>("api/catalog");
        var withoutToken = await _platform.Manufacturer().GetAsync<object>("api/catalog");
        var withForgedToken = await _platform.Manufacturer("not-a-real-token").GetAsync<object>("api/catalog");

        Assert.That(withToken.StatusCode, Is.EqualTo(HttpStatusCode.OK), withToken.Message);
        Assert.That(withoutToken.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(withoutToken.ErrorCode, Is.EqualTo(ErrorCodes.UNAUTHORIZED_ACCESS));
        Assert.That(withForgedToken.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }
}
