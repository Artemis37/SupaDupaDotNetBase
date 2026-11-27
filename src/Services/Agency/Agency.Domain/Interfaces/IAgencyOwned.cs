namespace Agency.Domain.Interfaces;

/// <summary>
/// Entities that belong to one agency. The Agency DbContext filters them to the calling agency automatically.
/// </summary>
public interface IAgencyOwned
{
    Guid AgencyId { get; set; }
}
