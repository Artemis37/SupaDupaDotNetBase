namespace Identity.Application.Services;

/// <summary>The one admin login. Without a username and password in configuration there is no admin.</summary>
public class AdminOptions
{
    public const string SectionName = "Admin";

    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;

    public bool Matches(string username, string password) =>
        Username.Length > 0 && Password.Length > 0
        && string.Equals(username, Username, StringComparison.OrdinalIgnoreCase)
        && password == Password;
}
