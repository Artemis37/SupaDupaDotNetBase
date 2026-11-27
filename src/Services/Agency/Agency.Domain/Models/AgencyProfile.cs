using Shared.Application.Interfaces;

namespace Agency.Domain.Models
{
    /// <summary>
    /// An agency. <see cref="Id"/> is the tenant id of the agency's Identity account and also its shard key.
    /// </summary>
    public class AgencyProfile : IAuditEntity
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Address { get; set; }

        // Audit properties
        public int? CreatedBy { get; set; }
        public DateTime? CreatedAt { get; set; }
        public int? UpdatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsDeleted { get; set; }
    }
}
