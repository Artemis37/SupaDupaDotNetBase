namespace Identity.Domain.Enums;

public enum AccountRole
{
    Manufacturer = 1,
    Agency = 2,

    /// <summary>Operates the platform (sync job, mock data). Comes from configuration, never from registration.</summary>
    Admin = 3
}
