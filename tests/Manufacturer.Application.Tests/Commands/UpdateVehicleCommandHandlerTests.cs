using Manufacturer.Application.Commands;
using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.Repositories;
using Moq;

namespace Manufacturer.Application.Tests.Commands;

[TestFixture]
public class UpdateVehicleCommandHandlerTests
{
    private static readonly Guid ManufacturerId = Guid.NewGuid();

    private Mock<IVehicleRepository> _mockRepository;
    private UpdateVehicleCommandHandler _handler;

    [SetUp]
    public void SetUp()
    {
        _mockRepository = new Mock<IVehicleRepository>();
        _handler = new UpdateVehicleCommandHandler(_mockRepository.Object, new TestCurrentUser(ManufacturerId, accountId: 7));
    }

    private static Vehicle ExistingVehicle(Guid ownerId, VehicleStatus status = VehicleStatus.Available) => new()
    {
        Id = 1,
        VariantId = 3,
        ManufacturerId = ownerId,
        Vin = "1HGCM82633A004352",
        Color = "Red",
        Status = status
    };

    [Test]
    public async Task Handle_UpdatesVehicle_WhenVehicleExistsAndOwned()
    {
        var existingVehicle = ExistingVehicle(ManufacturerId);
        var originalStamp = existingVehicle.ConcurrencyStamp;

        _mockRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(existingVehicle);
        _mockRepository.Setup(r => r.UpdateAsync(It.IsAny<Vehicle>())).Returns(Task.CompletedTask);
        _mockRepository.Setup(r => r.SaveChangesAsync()).ReturnsAsync(1);

        var result = await _handler.Handle(new UpdateVehicleCommand { Id = 1, Vin = "2HGCM82633A004353", Color = "Blue" });

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(existingVehicle.Vin, Is.EqualTo("2HGCM82633A004353"));
        Assert.That(existingVehicle.Color, Is.EqualTo("Blue"));
        Assert.That(existingVehicle.UpdatedBy, Is.EqualTo(7));
        Assert.That(existingVehicle.UpdatedAt, Is.Not.Null);
        Assert.That(existingVehicle.ConcurrencyStamp, Is.Not.EqualTo(originalStamp));

        _mockRepository.Verify(r => r.UpdateAsync(existingVehicle), Times.Once);
        _mockRepository.Verify(r => r.SaveChangesAsync(), Times.Once);
    }

    [Test]
    public async Task Handle_ReturnsFailure_WhenVehicleNotFound()
    {
        _mockRepository.Setup(r => r.GetByIdAsync(999)).ReturnsAsync((Vehicle?)null);

        var result = await _handler.Handle(new UpdateVehicleCommand { Id = 999, Vin = "1HGCM82633A004352", Color = "Red" });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo("Vehicle not found"));
        _mockRepository.Verify(r => r.UpdateAsync(It.IsAny<Vehicle>()), Times.Never);
        _mockRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }

    [Test]
    public async Task Handle_ReturnsFailure_WhenVehicleNotOwned()
    {
        _mockRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(ExistingVehicle(Guid.NewGuid()));

        var result = await _handler.Handle(new UpdateVehicleCommand { Id = 1, Vin = "1HGCM82633A004352", Color = "Red" });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo("Unauthorized to update this vehicle"));
        _mockRepository.Verify(r => r.UpdateAsync(It.IsAny<Vehicle>()), Times.Never);
        _mockRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }

    [Test]
    public async Task Handle_ReturnsFailure_WhenVehicleIsSold()
    {
        _mockRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(ExistingVehicle(ManufacturerId, VehicleStatus.Sold));

        var result = await _handler.Handle(new UpdateVehicleCommand { Id = 1, Vin = "1HGCM82633A004352", Color = "Blue" });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo("Sold vehicles cannot be changed"));
        _mockRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }

    [Test]
    public async Task Handle_ReturnsFailure_WhenNewVinBelongsToAnotherVehicle()
    {
        _mockRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(ExistingVehicle(ManufacturerId));
        _mockRepository.Setup(r => r.VinExistsAsync("2HGCM82633A004353")).ReturnsAsync(true);

        var result = await _handler.Handle(new UpdateVehicleCommand { Id = 1, Vin = "2HGCM82633A004353", Color = "Blue" });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Does.Contain("already exists"));
        _mockRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }
}
