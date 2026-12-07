namespace Schematron;

/// <summary>
/// Represents a <c>&lt;param&gt;</c> element declared at the schema level (dynamic runtime parameter)
/// or used in abstract pattern instantiation.
/// </summary>
/// <remarks>
/// At the schema level, <c>&lt;param name="..." [value="..."] [required="true|false"] [as="..." ]/&gt;</c>
/// declares a parameter that can be supplied programmatically at runtime via
/// <see cref="Validator.Parameters"/>, <see cref="Validator.SetParameter"/>, or the parameterized
/// <see cref="Validator.Validate(string, System.Collections.Generic.IReadOnlyDictionary{string, object?}?)"/>
/// overloads. When omitted at runtime, a declared <see cref="Value"/> expression is used as the default;
/// parameters without a default (or marked <c>required="true"</c>) must be provided at runtime.
/// <para>
/// Inside concrete patterns that reference an abstract pattern via <c>@is-a</c>,
/// <c>&lt;param name="..." value="..."/&gt;</c> supplies substitution values for <c>$name</c>
/// placeholders in the abstract pattern template.
/// </para>
/// </remarks>
public class Param
{
    string value = string.Empty;

    /// <summary>Gets or sets the parameter name (referenced as <c>$name</c> in XPath expressions or abstract patterns).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the default XPath expression or abstract-pattern substitution value.</summary>
    public string Value
    {
        get => value;
        set
        {
            this.value = value ?? string.Empty;
            if (this.value.Length > 0)
                HasDefault = true;
        }
    }

    /// <summary>Gets or sets a value indicating whether a default <c>@value</c> attribute was declared in the schema.</summary>
    public bool HasDefault { get; set; }

    /// <summary>Gets or sets a value indicating whether this parameter must be supplied at runtime.</summary>
    public bool Required { get; set; }

    /// <summary>Gets or sets the optional declared type for the parameter (<c>@as</c> attribute).</summary>
    public string? As { get; set; }
}
