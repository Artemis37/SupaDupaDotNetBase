namespace Identity.Application.Services;

/// <summary>The admin login from the settings. Without a username and password there is none, and only the admin accounts in the database work.</summary>
public class AdminOptions
{
    public const string SectionName = "Admin";

    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;

    public bool IsConfigured => Username.Length > 0 && Password.Length > 0;

    public bool Matches(string username, string password) =>
        IsConfigured && HasUsername(username) && password == Password;

    public bool HasUsername(string username) =>
        Username.Length > 0 && string.Equals(username, Username, StringComparison.OrdinalIgnoreCase);
}
