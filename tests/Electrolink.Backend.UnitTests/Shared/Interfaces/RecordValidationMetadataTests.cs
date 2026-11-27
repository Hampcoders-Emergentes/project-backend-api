using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace Electrolink.Backend.UnitTests.Shared.Interfaces;

/// <summary>
///     MVC refuses to bind a record whose primary-constructor property carries validation attributes
///     (<c>[property: Required]</c>): it throws InvalidOperationException on every request, which surfaced as a 500 on POST /api/v1/auth/refresh.
///     Validation attributes on positional record members must target the parameter (<c>[Required] string X</c>).
/// </summary>
public sealed class RecordValidationMetadataTests
{
    [Fact]
    public void No_record_puts_validation_attributes_on_a_constructor_bound_property()
    {
        var offenders =
            from type in typeof(Program).Assembly.GetTypes()
            where type.GetMethod("<Clone>$") is not null // C# record
            from ctor in type.GetConstructors()
            from parameter in ctor.GetParameters()
            let property = type.GetProperty(parameter.Name!, BindingFlags.Public | BindingFlags.Instance)
            where property is not null && property.GetCustomAttributes<ValidationAttribute>(inherit: true).Any()
            select $"{type.FullName}.{property.Name}";

        var list = offenders.Distinct().ToList();
        Assert.True(list.Count == 0, "Use [Required] (parameter target) instead of [property: ...] on: " + string.Join(", ", list));
    }
}
