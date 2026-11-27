using Manufacturer.Application.Commands;
using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.Repositories;
using Moq;

namespace Manufacturer.Application.Tests.Commands;

[TestFixture]
public class DeleteVehicleCommandHandlerTests
{
    private static readonly Guid ManufacturerId = Guid.NewGuid();

    private Mock<IVehicleRepository> _mockRepository;
    private DeleteVehicleCommandHandler _handler;

    [SetUp]
    public void SetUp()
    {
        _mockRepository = new Mock<IVehicleRepository>();
        _handler = new DeleteVehicleCommandHandler(_mockRepository.Object, new TestCurrentUser(ManufacturerId, accountId: 7));
    }

    [Test]
    public async Task Handle_SoftDeletesVehicle_WhenOwnedAndAvailable()
    {
        var vehicle = new Vehicle { Id = 1, ManufacturerId = ManufacturerId, Status = VehicleStatus.Available };
        _mockRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(vehicle);
        _mockRepository.Setup(r => r.SaveChangesAsync()).ReturnsAsync(1);

        var result = await _handler.Handle(new DeleteVehicleCommand { Id = 1 });

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(vehicle.IsDeleted, Is.True);
        Assert.That(vehicle.UpdatedBy, Is.EqualTo(7));
        Assert.That(vehicle.UpdatedAt, Is.Not.Null);
        _mockRepository.Verify(r => r.UpdateAsync(vehicle), Times.Once);
        _mockRepository.Verify(r => r.SaveChangesAsync(), Times.Once);
    }

    [Test]
    public async Task Handle_ReturnsFailure_WhenVehicleNotFound()
    {
        _mockRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync((Vehicle?)null);

        var result = await _handler.Handle(new DeleteVehicleCommand { Id = 1 });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo("Vehicle not found"));
        _mockRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }

    [Test]
    public async Task Handle_ReturnsFailure_WhenVehicleNotOwned()
    {
        var vehicle = new Vehicle { Id = 1, ManufacturerId = Guid.NewGuid() };
        _mockRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(vehicle);

        var result = await _handler.Handle(new DeleteVehicleCommand { Id = 1 });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo("Unauthorized to delete this vehicle"));
        Assert.That(vehicle.IsDeleted, Is.False);
        _mockRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }

    [Test]
    public async Task Handle_ReturnsFailure_WhenVehicleIsSold()
    {
        var vehicle = new Vehicle { Id = 1, ManufacturerId = ManufacturerId, Status = VehicleStatus.Sold };
        _mockRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(vehicle);

        var result = await _handler.Handle(new DeleteVehicleCommand { Id = 1 });

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo("Sold vehicles cannot be deleted"));
        Assert.That(vehicle.IsDeleted, Is.False);
    }
}
