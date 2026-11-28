namespace Pakar.Domain.Services;

/// <summary>Rules for a password that is changed or reset. Registration uses the same limits for users.</summary>
public static class PasswordRules
{
    public const int MinLength = 8;
    public const int AdminMinLength = 12;
    public const int MaxLength = 128;

    /// <summary>Returns the reason the password is not allowed, or null when it is.</summary>
    public static string? Validate(string? password, bool isAdmin)
    {
        var minimum = isAdmin ? AdminMinLength : MinLength;
        if (string.IsNullOrWhiteSpace(password) || password.Length < minimum)
            return $"Password must be at least {minimum} characters.";
        if (password.Length > MaxLength)
            return $"Password must be at most {MaxLength} characters.";
        return null;
    }
}
