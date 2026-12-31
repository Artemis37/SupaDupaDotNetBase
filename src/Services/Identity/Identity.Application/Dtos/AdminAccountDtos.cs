namespace Identity.Application.Dtos;

public class AdminAccountDto
{
    /// <summary>Null for the admin from the settings, which can't be changed or deleted here.</summary>
    public int? Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public DateTime? CreatedAt { get; set; }
}

public class UpdateAdminAccountRequest
{
    public string Username { get; set; } = string.Empty;

    /// <summary>Without one, the account keeps its password.</summary>
    public string? Password { get; set; }
}
