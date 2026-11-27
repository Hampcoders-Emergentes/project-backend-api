using System.Text.RegularExpressions;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Exceptions;

namespace Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;

public record Email
{
    public string Value { get; }

    private static readonly Regex EmailRegex = new(
        @"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    private Email(string value) => Value = value;

    public static Email From(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw new ArgumentException("Email cannot be empty.");

        var normalized = Normalize(raw);
        if (!IsValidEmail(normalized))
            throw new InvalidEmailException(raw);

        return new Email(normalized);
    }

    /// <summary>
    ///     Canonical form used for storage and every lookup (sign-in, sign-up, forgot-password): trimmed and lower-cased,
    ///     so an address matches whatever casing or surrounding spaces the user typed.
    /// </summary>
    public static string Normalize(string? raw) => (raw ?? "").Trim().ToLowerInvariant();
    
    private static bool IsValidEmail(string email)
        => EmailRegex.IsMatch(email);
}