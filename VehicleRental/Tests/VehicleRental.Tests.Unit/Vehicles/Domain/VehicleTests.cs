using Shouldly;
using VehicleRental.Common.ErrorHandling;
using VehicleRental.Vehicles.Domain;
using VehicleRental.Vehicles.Domain.Vehicles;

namespace VehicleTests.Tests.Unit.Vehicles.Domain;

public class VehicleTests
{
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    private Vehicle CreateValidVehicle(bool registrationNumberIsUnique = true)
    {
        return Vehicle.CreateNew("Test Vehicle", "XYZ123", GeoLocalization.Create(10, 10), registrationNumberIsUnique,
            _now);
    }

    private VehicleLegalDocument CreateValidLegalDocument()
    {
        return VehicleLegalDocument.CreateNew("Insurance", Guid.NewGuid(), _now.AddYears(1), _now);
    }

    [Fact]
    public void CreateNew_WithValidData_ShouldSucceed()
    {
        // Arrange
        const string name = "Test Vehicle";
        const string registrationNumber = "XYZ123";
        var geoLocalization = GeoLocalization.Create(10, 10);
        const bool registrationNumberIsUnique = true;

        // Act
        var vehicle = Vehicle.CreateNew(name, registrationNumber, geoLocalization, registrationNumberIsUnique, _now);

        // Assert
        vehicle.ShouldNotBeNull();
        vehicle.Id.ShouldNotBe(Guid.Empty);
        vehicle.Name.ShouldBe(name);
        vehicle.RegistrationNumber.ShouldBe(registrationNumber);
        vehicle.Status.ShouldBe(VehicleStatus.InVerification);
        vehicle.CurrentGeoLocalization.ShouldBe(geoLocalization);
        vehicle.CreatedAt.ShouldBe(_now);
        vehicle.UpdatedAt.ShouldBeNull();
        vehicle.LegalDocuments.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void CreateNew_WithInvalidName_ShouldThrowArgumentException(string name)
    {
        // Arrange
        const string registrationNumber = "XYZ123";
        var geoLocalization = GeoLocalization.Create(10, 10);
        const bool registrationNumberIsUnique = true;

        // Act & Assert
        Should.Throw<ArgumentException>(() =>
                Vehicle.CreateNew(name, registrationNumber, geoLocalization, registrationNumberIsUnique, _now))
            .ParamName.ShouldBe("name");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void CreateNew_WithInvalidRegistrationNumber_ShouldThrowArgumentException(string registrationNumber)
    {
        // Arrange
        const string name = "Test Vehicle";
        var geoLocalization = GeoLocalization.Create(10, 10);
        const bool registrationNumberIsUnique = true;

        // Act & Assert
        Should.Throw<ArgumentException>(() =>
                Vehicle.CreateNew(name, registrationNumber, geoLocalization, registrationNumberIsUnique, _now))
            .ParamName.ShouldBe("registrationNumber");
    }

    [Fact]
    public void CreateNew_WhenRegistrationNumberIsNotUnique_ShouldThrowBusinessRuleValidationException()
    {
        // Arrange
        const string name = "Test Vehicle";
        const string registrationNumber = "XYZ123";
        var geoLocalization = GeoLocalization.Create(10, 10);
        const bool registrationNumberIsUnique = false;

        // Act & Assert
        Should.Throw<BusinessRuleValidationException>(() =>
            Vehicle.CreateNew(name, registrationNumber, geoLocalization, registrationNumberIsUnique, _now));
    }

    [Fact]
    public void MakeAvailable_WhenVehicleIsInVerificationAndHasNoDocuments_ShouldThrowBusinessRuleValidationException()
    {
        // Arrange
        var vehicle = CreateValidVehicle(); // Status is InVerification by default

        // Act & Assert
        Should.Throw<BusinessRuleValidationException>(() => vehicle.MakeAvailable(_now));
    }

    [Fact]
    public void MakeAvailable_WhenVehicleIsArchivedAndHasNoDocuments_ShouldThrowBusinessRuleValidationException()
    {
        // Arrange
        var vehicle = CreateValidVehicle();

        // Act & Assert
        Should.Throw<BusinessRuleValidationException>(() => vehicle.MakeAvailable(_now));
    }


    [Fact]
    public void MakeAvailable_WhenVehicleIsArchivedAndHasDocuments_ShouldSucceed()
    {
        // Arrange
        var vehicle = CreateValidVehicle();
        var legalDocument = CreateValidLegalDocument();
        vehicle.AddLegalDocument(legalDocument);
        var makeAvailableTime = _now.AddSeconds(1);

        // Act
        vehicle.MakeAvailable(makeAvailableTime);

        // Assert
        vehicle.Status.ShouldBe(VehicleStatus.Available);
        vehicle.UpdatedAt.ShouldBe(makeAvailableTime);
    }

    [Fact]
    public void AddLegalDocument_ShouldAddDocumentToList()
    {
        // Arrange
        var vehicle = CreateValidVehicle();
        var legalDocument = CreateValidLegalDocument();

        // Act
        vehicle.AddLegalDocument(legalDocument);

        // Assert
        vehicle.LegalDocuments.ShouldNotBeEmpty();
        vehicle.LegalDocuments.Count.ShouldBe(1);
        vehicle.LegalDocuments[0].ShouldBe(legalDocument);
    }
}