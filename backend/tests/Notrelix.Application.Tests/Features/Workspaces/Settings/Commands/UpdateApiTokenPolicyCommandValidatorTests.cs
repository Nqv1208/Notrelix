using Notrelix.Application.Features.Workspaces.Settings.Commands.UpdateApiTokenPolicy;

namespace Notrelix.Application.Tests.Features.Workspaces.Settings.Commands;

public class UpdateApiTokenPolicyCommandValidatorTests
{
    private readonly UpdateApiTokenPolicyCommandValidator _validator = new();

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(365)]
    public void Validate_NoCapOrACapInsideTheRange_Passes(int? days)
    {
        var result = _validator.Validate(new UpdateApiTokenPolicyCommand(Guid.NewGuid(), days, 1));

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(366)]
    public void Validate_CapOutsideTheRange_Fails(int days)
    {
        var result = _validator.Validate(new UpdateApiTokenPolicyCommand(Guid.NewGuid(), days, 1));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(UpdateApiTokenPolicyCommand.MaxLifetimeDays));
    }

    [Fact]
    public void Validate_WithoutAStaleVersionGuard_Fails()
    {
        var result = _validator.Validate(new UpdateApiTokenPolicyCommand(Guid.NewGuid(), 30, 0));

        result.IsValid.Should().BeFalse();
    }
}
