using Pakar.Domain.Services;

namespace Pakar.Api.Tests;

public class PasswordRulesTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("        ", false)]
    [InlineData("1234567", false)]
    [InlineData("12345678901", true)]
    public void Short_or_blank_passwords_are_rejected(string? password, bool isAdmin)
    {
        Assert.NotNull(PasswordRules.Validate(password, isAdmin));
    }

    [Theory]
    [InlineData("12345678", false)]
    [InlineData("123456789012", true)]
    public void Minimum_length_depends_on_the_role(string password, bool isAdmin)
    {
        Assert.Null(PasswordRules.Validate(password, isAdmin));
    }

    [Fact]
    public void Too_long_password_is_rejected()
    {
        Assert.NotNull(PasswordRules.Validate(new string('a', PasswordRules.MaxLength + 1), isAdmin: false));
    }

    [Fact]
    public void Camera_cutoff_is_two_minutes_back()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(now.AddMinutes(-2), CameraActivity.Cutoff(now));
    }
}
