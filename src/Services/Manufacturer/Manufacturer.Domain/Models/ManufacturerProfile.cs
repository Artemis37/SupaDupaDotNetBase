using Shared.Application.Interfaces;

namespace Manufacturer.Domain.Models
{
    /// <summary>
    /// A manufacturer. <see cref="Id"/> is the tenant id of the manufacturer's Identity account.
    /// </summary>
    public class ManufacturerProfile : IAuditEntity
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Country { get; set; }

        // Audit properties
        public int? CreatedBy { get; set; }
        public DateTime? CreatedAt { get; set; }
        public int? UpdatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsDeleted { get; set; }

        public List<VehicleModel> Models { get; set; } = new();
    }
}
