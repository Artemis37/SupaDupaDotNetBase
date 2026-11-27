using System.ComponentModel.DataAnnotations;
using Manufacturer.Application.Commands;
using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.Repositories;
using Moq;
using Shared.Application.Security;

namespace Manufacturer.Application.Tests.Commands;

[TestFixture]
public class CreateBuyRequestCommandHandlerTests
{
    private static readonly Guid ManufacturerId = Guid.NewGuid();
    private static readonly Guid AgencyId = Guid.NewGuid();

    private Mock<IVehicleRepository> _vehicleRepository;
    private Mock<IVehicleVariantRepository> _variantRepository;
    private Mock<IBuyRequestRepository> _buyRequestRepository;
    private CreateBuyRequestCommandHandler _handler;

    [SetUp]
    public void SetUp()
    {
        _vehicleRepository = new Mock<IVehicleRepository>();
        _variantRepository = new Mock<IVehicleVariantRepository>();
        _buyRequestRepository = new Mock<IBuyRequestRepository>();
        _buyRequestRepository.Setup(r => r.AddAsync(It.IsAny<BuyRequest>())).ReturnsAsync((BuyRequest r) => r);
        _buyRequestRepository.Setup(r => r.SaveChangesAsync()).ReturnsAsync(1);

        _handler = new CreateBuyRequestCommandHandler(
            _vehicleRepository.Object,
            _variantRepository.Object,
            _buyRequestRepository.Object,
            new TestCurrentUser(AgencyId, role: Roles.Agency));
    }

    private static Vehicle StockVehicle(int id, Guid? manufacturerId = null, VehicleStatus status = VehicleStatus.Available)
    {
        var owner = manufacturerId ?? ManufacturerId;
        var model = new VehicleModel
        {
            Id = 1,
            ManufacturerId = owner,
            Name = "Roadster",
            Type = VehicleType.Car,
            Manufacturer = new ManufacturerProfile { Id = owner, Name = "Acme" }
        };
        var variant = new VehicleVariant { Id = 2, ModelId = 1, ManufacturerId = owner, Name = "GT", Price = 1000m, Model = model };

        return new Vehicle
        {
            Id = id,
            VariantId = variant.Id,
            ManufacturerId = owner,
            Vin = $"1HGCM82633A00{id:D4}",
            Color = "Red",
            Status = status,
            Variant = variant
        };
    }

    [Test]
    public async Task Handle_ByVariant_SellsRequestedQuantity()
    {
        var vehicles = new List<Vehicle> { StockVehicle(1), StockVehicle(2) };
        _variantRepository.Setup(r => r.GetByIdAsync(2)).ReturnsAsync(vehicles[0].Variant);
        _vehicleRepository.Setup(r => r.GetAvailableByVariantAsync(2, 2)).ReturnsAsync(vehicles);

        BuyRequest? saved = null;
        _buyRequestRepository.Setup(r => r.AddAsync(It.IsAny<BuyRequest>()))
            .Callback<BuyRequest>(r => saved = r)
            .ReturnsAsync((BuyRequest r) => r);

        var result = await _handler.Handle(new CreateBuyRequestCommand { VariantId = 2, Quantity = 2 });

        Assert.That(result.IsSuccess, Is.True, result.Error);
        Assert.That(saved, Is.Not.Null);
        Assert.That(saved.Status, Is.EqualTo(BuyRequestStatus.Accepted));
        Assert.That(saved.AgencyId, Is.EqualTo(AgencyId));
        Assert.That(saved.ManufacturerId, Is.EqualTo(ManufacturerId));
        Assert.That(saved.TotalAmount, Is.EqualTo(2000m));
        Assert.That(saved.Items, Has.Count.EqualTo(2));

        Assert.That(vehicles.All(v => v.Status == VehicleStatus.Sold), Is.True);
        Assert.That(vehicles.All(v => v.SoldToAgencyId == AgencyId), Is.True);

        Assert.That(result.Value.ManufacturerName, Is.EqualTo("Acme"));
        Assert.That(result.Value.Vehicles.Select(v => v.VehicleId), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(result.Value.Vehicles[0].ModelName, Is.EqualTo("Roadster"));
        Assert.That(result.Value.Vehicles[0].VariantName, Is.EqualTo("GT"));
        _buyRequestRepository.Verify(r => r.SaveChangesAsync(), Times.Once);
    }

    [Test]
    public async Task Handle_ByVariant_FailsWhenStockIsInsufficient()
    {
        var vehicles = new List<Vehicle> { StockVehicle(1) };
        _variantRepository.Setup(r => r.GetByIdAsync(2)).ReturnsAsync(vehicles[0].Variant);
        _vehicleRepository.Setup(r => r.GetAvailableByVariantAsync(2, 3)).ReturnsAsync(vehicles);

        var result = await _handler.Handle(new CreateBuyRequestCommand { VariantId = 2, Quantity = 3 });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Does.Contain("Insufficient stock").And.Contain("requested 3, available 1"));
        Assert.That(vehicles[0].Status, Is.EqualTo(VehicleStatus.Available));
        _buyRequestRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }

    [Test]
    public async Task Handle_ByVariant_FailsWhenVariantNotFound()
    {
        _variantRepository.Setup(r => r.GetByIdAsync(2)).ReturnsAsync((VehicleVariant?)null);

        var result = await _handler.Handle(new CreateBuyRequestCommand { VariantId = 2, Quantity = 1 });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo("Variant not found"));
    }

    [Test]
    public async Task Handle_SpecificVehicles_FailsWhenOneIsAlreadySold()
    {
        _vehicleRepository.Setup(r => r.GetByIdsWithDetailsAsync(It.IsAny<IReadOnlyCollection<int>>()))
            .ReturnsAsync(new List<Vehicle> { StockVehicle(1), StockVehicle(2, status: VehicleStatus.Sold) });

        var result = await _handler.Handle(new CreateBuyRequestCommand { VehicleIds = new List<int> { 1, 2 } });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo("Vehicles not available: 2"));
        _buyRequestRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }

    [Test]
    public async Task Handle_SpecificVehicles_FailsWhenOneDoesNotExist()
    {
        _vehicleRepository.Setup(r => r.GetByIdsWithDetailsAsync(It.IsAny<IReadOnlyCollection<int>>()))
            .ReturnsAsync(new List<Vehicle> { StockVehicle(1) });

        var result = await _handler.Handle(new CreateBuyRequestCommand { VehicleIds = new List<int> { 1, 99 } });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo("Vehicles not found: 99"));
    }

    [Test]
    public async Task Handle_SpecificVehicles_FailsWhenFromDifferentManufacturers()
    {
        _vehicleRepository.Setup(r => r.GetByIdsWithDetailsAsync(It.IsAny<IReadOnlyCollection<int>>()))
            .ReturnsAsync(new List<Vehicle> { StockVehicle(1), StockVehicle(2, Guid.NewGuid()) });

        var result = await _handler.Handle(new CreateBuyRequestCommand { VehicleIds = new List<int> { 1, 2 } });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Does.Contain("same manufacturer"));
    }

    [TestCase(null, null, null, false)]
    [TestCase(1, 2, null, true)]
    [TestCase(1, null, null, false)]
    [TestCase(null, 2, null, false)]
    [TestCase(null, null, new[] { 1, 2 }, true)]
    [TestCase(1, 2, new[] { 1 }, false)]
    public void Validate_RequiresExactlyOneWayOfBuying(int? variantId, int? quantity, int[]? vehicleIds, bool expectedValid)
    {
        var command = new CreateBuyRequestCommand
        {
            VariantId = variantId,
            Quantity = quantity,
            VehicleIds = vehicleIds?.ToList()
        };

        var isValid = Validator.TryValidateObject(command, new ValidationContext(command), new List<ValidationResult>(), true);

        Assert.That(isValid, Is.EqualTo(expectedValid));
    }
}
