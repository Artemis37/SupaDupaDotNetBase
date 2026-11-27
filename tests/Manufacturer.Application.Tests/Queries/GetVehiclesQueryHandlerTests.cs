using Manufacturer.Application.Queries;
using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.Repositories;
using Moq;

namespace Manufacturer.Application.Tests.Queries;

[TestFixture]
public class GetVehiclesQueryHandlerTests
{
    private static readonly Guid ManufacturerId = Guid.NewGuid();

    private Mock<IVehicleRepository> _mockRepository;
    private GetVehiclesQueryHandler _handler;
    private List<Vehicle> _testVehicles;

    [SetUp]
    public void SetUp()
    {
        _mockRepository = new Mock<IVehicleRepository>();
        _handler = new GetVehiclesQueryHandler(_mockRepository.Object, new TestCurrentUser(ManufacturerId));

        var model = new VehicleModel { Id = 1, ManufacturerId = ManufacturerId, Name = "Roadster", Type = VehicleType.Car };
        var variant = new VehicleVariant { Id = 2, ModelId = 1, ManufacturerId = ManufacturerId, Name = "GT", Price = 1000m, Model = model };

        _testVehicles = new List<Vehicle>
        {
            new() { Id = 1, VariantId = 2, ManufacturerId = ManufacturerId, Vin = "1HGCM82633A000001", Color = "Red", Variant = variant, CreatedAt = DateTime.UtcNow.AddDays(-10) },
            new() { Id = 2, VariantId = 2, ManufacturerId = ManufacturerId, Vin = "1HGCM82633A000002", Color = "Blue", Variant = variant, CreatedAt = DateTime.UtcNow.AddDays(-5) },
            new() { Id = 3, VariantId = 2, ManufacturerId = ManufacturerId, Vin = "1HGCM82633A000003", Color = "Black", Status = VehicleStatus.Sold, Variant = variant, CreatedAt = DateTime.UtcNow.AddDays(-2) }
        };
    }

    [Test]
    public async Task Handle_ReturnsAllVehicles_WhenNoFilters()
    {
        _mockRepository.Setup(r => r.GetPagedAsync(ManufacturerId, null, null, null, 1, 10))
            .ReturnsAsync((_testVehicles, 3));

        var result = await _handler.Handle(new GetVehiclesQuery { PageNumber = 1, PageSize = 10 });

        Assert.That(result.Items, Has.Count.EqualTo(3));
        Assert.That(result.TotalCount, Is.EqualTo(3));
        Assert.That(result.PageNumber, Is.EqualTo(1));
        Assert.That(result.PageSize, Is.EqualTo(10));
    }

    [Test]
    public async Task Handle_PassesFiltersToRepository()
    {
        var sold = _testVehicles.Where(v => v.Status == VehicleStatus.Sold).ToList();
        _mockRepository.Setup(r => r.GetPagedAsync(ManufacturerId, 2, VehicleStatus.Sold, "0003", 1, 10))
            .ReturnsAsync((sold, 1));

        var result = await _handler.Handle(new GetVehiclesQuery
        {
            VariantId = 2,
            Status = VehicleStatus.Sold,
            SearchText = "0003",
            PageNumber = 1,
            PageSize = 10
        });

        Assert.That(result.Items, Has.Count.EqualTo(1));
        Assert.That(result.Items[0].Vin, Is.EqualTo("1HGCM82633A000003"));
        Assert.That(result.Items[0].Status, Is.EqualTo(VehicleStatus.Sold));
    }

    [Test]
    public async Task Handle_ReturnsPagedResults_WhenPaginationApplied()
    {
        _mockRepository.Setup(r => r.GetPagedAsync(ManufacturerId, null, null, null, 2, 2))
            .ReturnsAsync((_testVehicles.Skip(2).Take(2).ToList(), 3));

        var result = await _handler.Handle(new GetVehiclesQuery { PageNumber = 2, PageSize = 2 });

        Assert.That(result.Items, Has.Count.EqualTo(1));
        Assert.That(result.TotalCount, Is.EqualTo(3));
        Assert.That(result.TotalPages, Is.EqualTo(2));
    }

    [Test]
    public async Task Handle_ReturnsEmptyList_WhenNoVehiclesMatch()
    {
        _mockRepository.Setup(r => r.GetPagedAsync(ManufacturerId, null, null, "NONEXISTENT", 1, 10))
            .ReturnsAsync((new List<Vehicle>(), 0));

        var result = await _handler.Handle(new GetVehiclesQuery { SearchText = "NONEXISTENT" });

        Assert.That(result.Items, Is.Empty);
        Assert.That(result.TotalCount, Is.EqualTo(0));
    }

    [Test]
    public async Task Handle_ReturnsCorrectVehicleDto_WithAllProperties()
    {
        _mockRepository.Setup(r => r.GetPagedAsync(ManufacturerId, null, null, null, 1, 10))
            .ReturnsAsync((_testVehicles, 3));

        var result = await _handler.Handle(new GetVehiclesQuery());
        var dto = result.Items[0];

        Assert.That(dto.Id, Is.EqualTo(1));
        Assert.That(dto.VariantId, Is.EqualTo(2));
        Assert.That(dto.VariantName, Is.EqualTo("GT"));
        Assert.That(dto.ModelId, Is.EqualTo(1));
        Assert.That(dto.ModelName, Is.EqualTo("Roadster"));
        Assert.That(dto.Type, Is.EqualTo(VehicleType.Car));
        Assert.That(dto.Vin, Is.EqualTo("1HGCM82633A000001"));
        Assert.That(dto.Color, Is.EqualTo("Red"));
        Assert.That(dto.Status, Is.EqualTo(VehicleStatus.Available));
        Assert.That(dto.CreatedAt, Is.Not.Null);
    }
}
