using System.Globalization;
using System.Xml;
using System.Xml.XPath;
using System.Xml.Xsl;

namespace Schematron;

/// <summary>
/// Represents either an XPath expression variable binding (from <c>&lt;let&gt;</c> or a
/// default <c>&lt;param value="..."/&gt;</c>) or a pre-supplied runtime parameter value.
/// </summary>
readonly struct VariableBinding
{
    readonly string? expression;
    readonly object? runtimeValue;

    VariableBinding(string? expression, object? runtimeValue, XPathResultType resultType, bool isRuntimeParam)
    {
        this.expression = expression;
        this.runtimeValue = runtimeValue;
        ResultType = resultType;
        IsRuntimeParam = isRuntimeParam;
    }

    public bool IsRuntimeParam { get; }

    public string Expression => expression ?? string.Empty;

    public object RuntimeValue => runtimeValue ?? string.Empty;

    public XPathResultType ResultType { get; }

    public static VariableBinding FromExpression(string expression)
        => new(expression, null, XPathResultType.Any, false);

    public static VariableBinding FromRuntimeValue(object? value)
    {
        var (normalized, resultType) = NormalizeRuntimeValue(value);
        return new(null, normalized, resultType, true);
    }

    static (object Value, XPathResultType ResultType) NormalizeRuntimeValue(object? value) => value switch
    {
        null => (string.Empty, XPathResultType.String),
        string s => (s, XPathResultType.String),
        bool b => (b, XPathResultType.Boolean),
        double d => (d, XPathResultType.Number),
        float f => ((double)f, XPathResultType.Number),
        decimal m => ((double)m, XPathResultType.Number),
        int i => ((double)i, XPathResultType.Number),
        long l => ((double)l, XPathResultType.Number),
        short s => ((double)s, XPathResultType.Number),
        byte b => ((double)b, XPathResultType.Number),
        sbyte sb => ((double)sb, XPathResultType.Number),
        ushort us => ((double)us, XPathResultType.Number),
        uint ui => ((double)ui, XPathResultType.Number),
        ulong ul => ((double)ul, XPathResultType.Number),
        XPathNavigator nav => (nav.Clone().Select("."), XPathResultType.NodeSet),
        XPathNodeIterator iter => (iter, XPathResultType.NodeSet),
        IXPathNavigable navigable => (navigable.CreateRequiredNavigator().Select("."), XPathResultType.NodeSet),
        DateTime dt => (XmlConvert.ToString(dt, XmlDateTimeSerializationMode.RoundtripKind), XPathResultType.String),
        DateTimeOffset dto => (XmlConvert.ToString(dto), XPathResultType.String),
        TimeSpan ts => (XmlConvert.ToString(ts), XPathResultType.String),
        _ => (Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty, XPathResultType.String),
    };
}

/// <summary>
/// An <see cref="XsltContext"/> that resolves XPath variable references from Schematron
/// <c>&lt;let&gt;</c> declarations and dynamic runtime <c>&lt;param&gt;</c> values.
/// </summary>
sealed class SchematronXsltContext : XsltContext
{
    readonly Dictionary<string, VariableBinding> variables;
    readonly XPathNavigator? contextNode;
    readonly HashSet<string> evaluating = new(StringComparer.Ordinal);

    /// <summary>
    /// Thread-local ambient context for the current Schematron evaluation. Used by
    /// <see cref="Schematron.Formatters.FormatterBase"/> to resolve variables inside
    /// <c>&lt;value-of&gt;</c> message expressions without changing the formatter API.
    /// </summary>
    [ThreadStatic]
    internal static SchematronXsltContext? Current;

    /// <summary>
    /// Creates a load-time (stub) context for schema loading. Variables return empty strings.
    /// Useful for passing to <see cref="XPathExpression.SetContext(IXmlNamespaceResolver)"/> when the
    /// expression contains variable references but actual values are not yet available.
    /// </summary>
    public static SchematronXsltContext ForLoading(XmlNamespaceManager nsManager)
        => new(new Dictionary<string, VariableBinding>(StringComparer.Ordinal), null, nsManager);

    /// <summary>
    /// Initialises a new instance from accumulated <c>&lt;let&gt;</c> declarations and runtime
    /// <c>&lt;param&gt;</c> values, evaluated in the order schema → runtime params → pattern → rule
    /// (inner declarations shadow outer ones).
    /// </summary>
    public SchematronXsltContext(
        Dictionary<string, VariableBinding> variables,
        XPathNavigator? contextNode,
        XmlNamespaceManager nsManager)
        : base(new NameTable())
    {
        this.variables = variables;
        this.contextNode = contextNode;

        // Copy prefix→namespace mappings so the context can resolve namespace prefixes used
        // in variable-value XPath expressions.
        foreach (string prefix in nsManager)
        {
            if (string.IsNullOrEmpty(prefix)) continue;
            // "xml" and "xmlns" are reserved and cannot be re-added.
            if (prefix == "xml" || prefix == "xmlns") continue;
            var ns = nsManager.LookupNamespace(prefix) ?? string.Empty;
            if (ns.Length > 0)
            {
                try { AddNamespace(prefix, ns); }
                catch (ArgumentException) { /* reserved or invalid – skip */ }
            }
        }
    }

    /// <inheritdoc />
    public override bool Whitespace => false;

    /// <inheritdoc />
    public override bool PreserveWhitespace(XPathNavigator node) => false;

    /// <inheritdoc />
    public override int CompareDocument(string baseUri, string nextbaseUri) => 0;

    /// <inheritdoc />
    public override IXsltContextFunction ResolveFunction(string prefix, string name, XPathResultType[] argTypes)
        => throw new NotSupportedException($"External function '{name}' is not supported.");

    /// <inheritdoc />
    public override IXsltContextVariable ResolveVariable(string prefix, string name)
    {
        if (variables.TryGetValue(name, out var binding))
        {
            if (binding.IsRuntimeParam)
                return new RuntimeParamVariable(binding.RuntimeValue, binding.ResultType);

            return new LetVariable(name, binding.Expression, contextNode, evaluating);
        }

        // Return an empty-string variable for undefined references rather than throwing,
        // so that schemas with forward-declared variables do not crash during evaluation.
        return new LetVariable(name, string.Empty, contextNode, evaluating);
    }

    /// <summary>
    /// Returns the raw string value for a variable by name, or <see langword="null"/> if not found.
    /// </summary>
    public string? GetVariableValue(string name)
    {
        if (!variables.TryGetValue(name, out var binding))
            return null;

        return binding.IsRuntimeParam
            ? FormatXPathResult(binding.RuntimeValue)
            : binding.Expression;
    }

    /// <summary>
    /// Formats an evaluated XPath result as a string using XPath 1.0 string conversion rules.
    /// </summary>
    internal static string? FormatXPathResult(object? evaluated) => evaluated switch
    {
        null => null,
        string s => s,
        bool b => b ? "true" : "false",
        double d when double.IsNaN(d) => "NaN",
        double d when double.IsPositiveInfinity(d) => "Infinity",
        double d when double.IsNegativeInfinity(d) => "-Infinity",
        double d when d == 0 => "0",
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        XPathNavigator nav => nav.Value,
        XPathNodeIterator nodes => ConcatenateNodes(nodes),
        _ => Convert.ToString(evaluated, CultureInfo.InvariantCulture),
    };

    static string ConcatenateNodes(XPathNodeIterator nodes)
    {
        var result = string.Empty;
        while (nodes.MoveNext())
            result += nodes.CurrentOrThrow().Value;
        return result;
    }

    sealed class LetVariable(
        string name,
        string expr,
        XPathNavigator? context,
        HashSet<string> evaluating) : IXsltContextVariable
    {
        public bool IsLocal => true;
        public bool IsParam => false;
        public XPathResultType VariableType => XPathResultType.Any;

        public object Evaluate(XsltContext xsltContext)
        {
            if (string.IsNullOrEmpty(expr) || context is null)
                return string.Empty;

            if (!evaluating.Add(name))
                return string.Empty;

            try
            {
                var compiled = context.Compile(expr);
                compiled.SetContext(xsltContext);
                return context.Evaluate(compiled);
            }
            catch
            {
                return string.Empty;
            }
            finally
            {
                evaluating.Remove(name);
            }
        }
    }

    sealed class RuntimeParamVariable(object value, XPathResultType resultType) : IXsltContextVariable
    {
        public bool IsLocal => false;
        public bool IsParam => true;
        public XPathResultType VariableType => resultType;

        public object Evaluate(XsltContext xsltContext) => value switch
        {
            XPathNavigator nav => nav.Clone(),
            XPathNodeIterator iter => iter.Clone(),
            _ => value,
        };
    }
}
