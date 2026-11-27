using Manufacturer.Application.Commands;
using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.Repositories;
using Moq;

namespace Manufacturer.Application.Tests.Commands;

[TestFixture]
public class CreateVehicleCommandHandlerTests
{
    private static readonly Guid ManufacturerId = Guid.NewGuid();

    private Mock<IVehicleRepository> _vehicleRepository;
    private Mock<IVehicleVariantRepository> _variantRepository;
    private CreateVehicleCommandHandler _handler;

    [SetUp]
    public void SetUp()
    {
        _vehicleRepository = new Mock<IVehicleRepository>();
        _variantRepository = new Mock<IVehicleVariantRepository>();
        _handler = new CreateVehicleCommandHandler(
            _vehicleRepository.Object,
            _variantRepository.Object,
            new TestCurrentUser(ManufacturerId));
    }

    private void SetupVariant(Guid ownerId)
    {
        _variantRepository.Setup(r => r.GetByIdAsync(5))
            .ReturnsAsync(new VehicleVariant { Id = 5, ModelId = 2, ManufacturerId = ownerId, Name = "GT", Price = 1000m });
    }

    [Test]
    public async Task Handle_CreatesVehicle_WithCorrectProperties()
    {
        SetupVariant(ManufacturerId);

        Vehicle? capturedVehicle = null;
        _vehicleRepository.Setup(r => r.AddAsync(It.IsAny<Vehicle>()))
            .Callback<Vehicle>(v =>
            {
                v.Id = 42;
                capturedVehicle = v;
            })
            .ReturnsAsync((Vehicle v) => v);
        _vehicleRepository.Setup(r => r.SaveChangesAsync()).ReturnsAsync(1);

        var result = await _handler.Handle(new CreateVehicleCommand
        {
            VariantId = 5,
            Vin = "1HGCM82633A004352",
            Color = " Red "
        });

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(42));
        _vehicleRepository.Verify(r => r.AddAsync(It.IsAny<Vehicle>()), Times.Once);
        _vehicleRepository.Verify(r => r.SaveChangesAsync(), Times.Once);

        Assert.That(capturedVehicle, Is.Not.Null);
        Assert.That(capturedVehicle.VariantId, Is.EqualTo(5));
        Assert.That(capturedVehicle.ManufacturerId, Is.EqualTo(ManufacturerId));
        Assert.That(capturedVehicle.Vin, Is.EqualTo("1HGCM82633A004352"));
        Assert.That(capturedVehicle.Color, Is.EqualTo("Red"));
        Assert.That(capturedVehicle.Status, Is.EqualTo(VehicleStatus.Available));
        Assert.That(capturedVehicle.IsDeleted, Is.False);
    }

    [Test]
    public async Task Handle_ReturnsFailure_WhenVariantNotFound()
    {
        _variantRepository.Setup(r => r.GetByIdAsync(5)).ReturnsAsync((VehicleVariant?)null);

        var result = await _handler.Handle(new CreateVehicleCommand { VariantId = 5, Vin = "1HGCM82633A004352", Color = "Red" });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo("Variant not found"));
        _vehicleRepository.Verify(r => r.AddAsync(It.IsAny<Vehicle>()), Times.Never);
    }

    [Test]
    public async Task Handle_ReturnsFailure_WhenVariantBelongsToAnotherManufacturer()
    {
        SetupVariant(Guid.NewGuid());

        var result = await _handler.Handle(new CreateVehicleCommand { VariantId = 5, Vin = "1HGCM82633A004352", Color = "Red" });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo("Unauthorized to add vehicles to this variant"));
        _vehicleRepository.Verify(r => r.AddAsync(It.IsAny<Vehicle>()), Times.Never);
    }

    [Test]
    public async Task Handle_ReturnsFailure_WhenVinAlreadyExists()
    {
        SetupVariant(ManufacturerId);
        _vehicleRepository.Setup(r => r.VinExistsAsync("1HGCM82633A004352")).ReturnsAsync(true);

        var result = await _handler.Handle(new CreateVehicleCommand { VariantId = 5, Vin = "1HGCM82633A004352", Color = "Red" });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Does.Contain("already exists"));
        _vehicleRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }
}
