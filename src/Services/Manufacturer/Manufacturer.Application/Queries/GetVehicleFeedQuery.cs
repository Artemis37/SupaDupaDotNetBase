using System.ComponentModel.DataAnnotations;
using Manufacturer.Application.Dtos;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Manufacturer.Application.Queries;

/// <summary>One page of all vehicles, ordered by id. Ask for the next page with the last id received.</summary>
public class GetVehicleFeedQuery : IQuery<List<VehicleFeedItemDto>>
{
    [Range(0, int.MaxValue, ErrorMessage = "AfterId must be 0 or more")]
    public int AfterId { get; set; }

    [Range(1, 1000, ErrorMessage = "Take must be between 1 and 1000")]
    public int Take { get; set; } = 500;
}

[Logging]
[Validation]
public class GetVehicleFeedQueryHandler : IQueryHandler<GetVehicleFeedQuery, List<VehicleFeedItemDto>>
{
    private readonly IVehicleRepository _vehicleRepository;

    public GetVehicleFeedQueryHandler(IVehicleRepository vehicleRepository)
    {
        _vehicleRepository = vehicleRepository;
    }

    public async Task<List<VehicleFeedItemDto>> Handle(GetVehicleFeedQuery query)
    {
        var vehicles = await _vehicleRepository.GetAfterAsync(query.AfterId, query.Take);

        return vehicles.Select(v => new VehicleFeedItemDto
        {
            Id = v.Id,
            ManufacturerId = v.ManufacturerId,
            ManufacturerName = v.Variant!.Model!.Manufacturer!.Name,
            ModelName = v.Variant.Model.Name,
            VariantId = v.VariantId,
            VariantName = v.Variant.Name,
            Price = v.Variant.Price,
            Vin = v.Vin,
            Color = v.Color,
            Status = v.Status
        }).ToList();
    }
}
