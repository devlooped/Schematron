using System.Xml;
using System.Xml.XPath;
using Xunit;

namespace Schematron.Tests;

public class RuntimeParameterTests
{
    const string RuntimeParamsSchemaPath = "./Content/runtime-params.sch";

    [Fact]
    public void Schema_LoadsParamMetadata_DefaultsRequiredAndAs()
    {
        var schema = new Schema();
        schema.Load(XmlReader.Create(RuntimeParamsSchemaPath));

        Xunit.Assert.Equal(5, schema.Params.Count);

        var tenantId = schema.Params["tenantId"];
        Xunit.Assert.False(tenantId.HasDefault);
        Xunit.Assert.True(tenantId.Required);
        Xunit.Assert.Equal(string.Empty, tenantId.Value);
        Xunit.Assert.Null(tenantId.As);

        var maxTotal = schema.Params["maxTotal"];
        Xunit.Assert.True(maxTotal.HasDefault);
        Xunit.Assert.False(maxTotal.Required);
        Xunit.Assert.Equal("100", maxTotal.Value);
        Xunit.Assert.Equal("xs:decimal", maxTotal.As);

        var optionalNote = schema.Params["optionalNote"];
        Xunit.Assert.False(optionalNote.HasDefault);
        Xunit.Assert.False(optionalNote.Required);
    }

    [Fact]
    public void Schema_MissingParamName_ThrowsBadSchemaException()
    {
        const string sch = """
            <schema xmlns="http://purl.oclc.org/dsdl/schematron">
              <param value="10"/>
            </schema>
            """;

        var schema = new Schema();
        Xunit.Assert.Throws<BadSchemaException>(() => schema.Load(new StringReader(sch)));
    }

    [Fact]
    public void Schema_InvalidRequiredAttribute_ThrowsBadSchemaException()
    {
        const string sch = """
            <schema xmlns="http://purl.oclc.org/dsdl/schematron">
              <param name="limit" required="maybe"/>
            </schema>
            """;

        var schema = new Schema();
        Xunit.Assert.Throws<BadSchemaException>(() => schema.Load(new StringReader(sch)));
    }

    [Fact]
    public void Validate_WithRequiredParamAndDefaults_Succeeds()
    {
        var validator = new Validator();
        validator.AddSchema(RuntimeParamsSchemaPath);

        var result = validator.Validate(
            new StringReader("<order tenant='acme' currency='USD' total='50'/>"),
            new Dictionary<string, object?> { ["tenantId"] = "acme" });

        Xunit.Assert.NotNull(result);
    }

    [Fact]
    public void Validate_MissingRequiredParam_ThrowsArgumentException()
    {
        var validator = new Validator();
        validator.AddSchema(RuntimeParamsSchemaPath);

        var ex = Xunit.Assert.Throws<ArgumentException>(() =>
            validator.Validate(new StringReader("<order tenant='acme' currency='USD' total='50'/>")));

        Xunit.Assert.Contains("tenantId", ex.Message);
    }

    [Fact]
    public void Validate_NullRequiredParam_ThrowsArgumentException()
    {
        var validator = new Validator();
        validator.AddSchema(RuntimeParamsSchemaPath);

        var ex = Xunit.Assert.Throws<ArgumentException>(() =>
            validator.Validate(
                new StringReader("<order tenant='acme' currency='USD' total='50'/>"),
                new Dictionary<string, object?> { ["tenantId"] = null }));

        Xunit.Assert.Contains("tenantId", ex.Message);
    }

    [Fact]
    public void Validate_UndeclaredParam_ThrowsArgumentException()
    {
        var validator = new Validator();
        validator.AddSchema(RuntimeParamsSchemaPath);

        var ex = Xunit.Assert.Throws<ArgumentException>(() =>
            validator.Validate(
                new StringReader("<order tenant='acme' currency='USD' total='50'/>"),
                new Dictionary<string, object?>
                {
                    ["tenantId"] = "acme",
                    ["undeclared"] = 42,
                }));

        Xunit.Assert.Contains("undeclared", ex.Message);
    }

    [Fact]
    public void Validate_CannotOverrideLetVariableAsRuntimeParam()
    {
        var validator = new Validator();
        validator.AddSchema(RuntimeParamsSchemaPath);

        // warningLimit is a <let>, not a <param>, so passing it as a runtime parameter is rejected.
        var ex = Xunit.Assert.Throws<ArgumentException>(() =>
            validator.Validate(
                new StringReader("<order tenant='acme' currency='USD' total='50'/>"),
                new Dictionary<string, object?>
                {
                    ["tenantId"] = "acme",
                    ["warningLimit"] = 999,
                }));

        Xunit.Assert.Contains("warningLimit", ex.Message);
    }

    [Fact]
    public void Validate_OverridesDefaultsAndFormatsNumericBooleanStringInValueOf()
    {
        var validator = new Validator();
        validator.AddSchema(RuntimeParamsSchemaPath);

        var ex = Xunit.Assert.Throws<ValidationException>(() =>
            validator.Validate(
                new StringReader("<order tenant='acme' currency='USD' total='250'/>"),
                new Dictionary<string, object?>
                {
                    ["tenantId"] = "acme",
                    ["currency"] = "EUR",
                    ["maxTotal"] = 200m,
                    ["allowZero"] = false,
                }));

        Xunit.Assert.Contains("EUR", ex.Message);
        Xunit.Assert.Contains("200", ex.Message);
    }

    [Fact]
    public void Validate_LetReferencingParam_UsesRuntimeOverride()
    {
        var validator = new Validator();
        validator.AddSchema(RuntimeParamsSchemaPath);

        // maxTotal = 500 => warningLimit = 400. Order total 450 triggers the <report>.
        var ex = Xunit.Assert.Throws<ValidationException>(() =>
            validator.Validate(
                new StringReader("<order tenant='acme' currency='USD' total='450'/>"),
                new Dictionary<string, object?>
                {
                    ["tenantId"] = "acme",
                    ["maxTotal"] = 500,
                }));

        Xunit.Assert.Contains("400", ex.Message);
    }

    [Fact]
    public void Validate_BooleanParam_WorksDirectlyInAssertAndReport()
    {
        var validator = new Validator();
        validator.AddSchema(RuntimeParamsSchemaPath);

        // With allowZero = false (default), total = 0 fails.
        var ex = Xunit.Assert.Throws<ValidationException>(() =>
            validator.Validate(
                new StringReader("<order tenant='acme' currency='USD' total='0'/>"),
                new Dictionary<string, object?> { ["tenantId"] = "acme" }));
        Xunit.Assert.Contains("false", ex.Message);

        // With allowZero = true, total = 0 passes (also verifies validator reuse after failure).
        var result = validator.Validate(
            new StringReader("<order tenant='acme' currency='USD' total='0'/>"),
            new Dictionary<string, object?>
            {
                ["tenantId"] = "acme",
                ["allowZero"] = true,
            });
        Xunit.Assert.NotNull(result);
    }

    [Fact]
    public void Validate_StringParamWithQuotesAndSpecialChars_EvaluatesLiterally()
    {
        var validator = new Validator();
        validator.AddSchema(RuntimeParamsSchemaPath);

        const string tenant = "O'Reilly & \"Sons\"";
        var doc = new XmlDocument();
        var order = doc.CreateElement("order");
        order.SetAttribute("tenant", tenant);
        order.SetAttribute("currency", "USD");
        order.SetAttribute("total", "10");
        doc.AppendChild(order);

        validator.ValidateSchematron(doc, new Dictionary<string, object?>
        {
            ["tenantId"] = tenant,
        });
    }

    [Fact]
    public void Validator_PersistentParameters_MergedWithPerCallWithoutMutation()
    {
        var validator = new Validator()
            .SetParameter("tenantId", "acme")
            .SetParameter("currency", "USD");

        // Adding schema after setting parameters must not fail or clear parameters.
        validator.AddSchema(RuntimeParamsSchemaPath);
        Xunit.Assert.Equal("acme", validator.Parameters["tenantId"]);

        // Per-call override for currency applies only to this call.
        validator.Validate(
            new StringReader("<order tenant='acme' currency='GBP' total='50'/>"),
            new Dictionary<string, object?> { ["currency"] = "GBP" });

        // Persistent parameters remain unchanged for the next call.
        Xunit.Assert.Equal("USD", validator.Parameters["currency"]);
        Xunit.Assert.False(validator.Parameters.ContainsKey("maxTotal"));

        validator.Validate(new StringReader("<order tenant='acme' currency='USD' total='50'/>"));
    }

    [Fact]
    public void Validate_ParamInRuleContextAndVisitEach()
    {
        const string sch = """
            <schema xmlns="http://purl.oclc.org/dsdl/schematron">
              <param name="targetCategory" value="'books'"/>
              <param name="targetStatus" value="'active'"/>
              <pattern>
                <rule context="catalog[@category = $targetCategory]" visit-each="item[@status = $targetStatus]">
                  <assert test="number(@price) &gt; 0">Active item must have positive price.</assert>
                </rule>
              </pattern>
            </schema>
            """;

        var validator = new Validator();
        validator.AddSchema(new StringReader(sch));

        const string xml = """
            <catalog category="electronics">
              <item status="pending" price="0"/>
              <item status="active" price="10"/>
            </catalog>
            """;

        // Matching electronics + pending hits the price="0" item -> fails.
        Xunit.Assert.Throws<ValidationException>(() =>
            validator.Validate(
                new StringReader(xml),
                new Dictionary<string, object?>
                {
                    ["targetCategory"] = "electronics",
                    ["targetStatus"] = "pending",
                }));

        // Matching electronics + active hits only price="10" -> passes.
        validator.Validate(
            new StringReader(xml),
            new Dictionary<string, object?>
            {
                ["targetCategory"] = "electronics",
                ["targetStatus"] = "active",
            });
    }

    [Fact]
    public void Validate_ParamInPhaseWhenCondition()
    {
        const string sch = """
            <schema xmlns="http://purl.oclc.org/dsdl/schematron" defaultPhase="strict">
              <param name="strictMode" value="false()"/>
              <phase id="strict" when="$strictMode">
                <active pattern="p1"/>
              </phase>
              <pattern id="p1">
                <rule context="item">
                  <assert test="@id">Item must have @id.</assert>
                </rule>
              </pattern>
            </schema>
            """;

        var validator = new Validator();
        validator.AddSchema(new StringReader(sch));

        // When strictMode = false, phase is skipped -> invalid <item/> passes.
        validator.Validate(new StringReader("<item/>"), new Dictionary<string, object?> { ["strictMode"] = false });

        // When strictMode = true, phase executes -> <item/> fails.
        Xunit.Assert.Throws<ValidationException>(() =>
            validator.Validate(new StringReader("<item/>"), new Dictionary<string, object?> { ["strictMode"] = true }));
    }

    [Fact]
    public void Validate_NavigatorParam_SupportsExternalLookupDocument()
    {
        const string sch = """
            <schema xmlns="http://purl.oclc.org/dsdl/schematron">
              <param name="allowedCodes"/>
              <pattern>
                <rule context="order">
                  <assert test="$allowedCodes/codes/code = @code">Code '<value-of select="@code"/>' is not allowed.</assert>
                </rule>
              </pattern>
            </schema>
            """;

        var validator = new Validator();
        validator.AddSchema(new StringReader(sch));

        var lookup = new XPathDocument(new StringReader("<codes><code>A1</code><code>B2</code></codes>"));

        validator.Validate(
            new StringReader("<order code='B2'/>"),
            new Dictionary<string, object?> { ["allowedCodes"] = lookup });

        var ex = Xunit.Assert.Throws<ValidationException>(() =>
            validator.Validate(
                new StringReader("<order code='Z9'/>"),
                new Dictionary<string, object?> { ["allowedCodes"] = lookup }));

        Xunit.Assert.Contains("Z9", ex.Message);
    }

    [Fact]
    public void Validate_MultipleSchemas_RoutesDeclaredParametersPerSchema()
    {
        const string sch1 = """
            <schema xmlns="http://purl.oclc.org/dsdl/schematron">
              <param name="minAge"/>
              <pattern>
                <rule context="person">
                  <assert test="number(@age) &gt;= $minAge">Too young.</assert>
                </rule>
              </pattern>
            </schema>
            """;

        const string sch2 = """
            <schema xmlns="http://purl.oclc.org/dsdl/schematron">
              <param name="country"/>
              <pattern>
                <rule context="person">
                  <assert test="@country = $country">Wrong country.</assert>
                </rule>
              </pattern>
            </schema>
            """;

        var validator = new Validator();
        validator.AddSchema(new StringReader(sch1));
        validator.AddSchema(new StringReader(sch2));

        validator.Validate(
            new StringReader("<person age='25' country='US'/>"),
            new Dictionary<string, object?>
            {
                ["minAge"] = 18,
                ["country"] = "US",
            });

        Xunit.Assert.Throws<ValidationException>(() =>
            validator.Validate(
                new StringReader("<person age='25' country='CA'/>"),
                new Dictionary<string, object?>
                {
                    ["minAge"] = 18,
                    ["country"] = "US",
                }));
    }

    [Fact]
    public void Validate_PatternLetShadowsSchemaParamLocally()
    {
        const string sch = """
            <schema xmlns="http://purl.oclc.org/dsdl/schematron">
              <param name="limit" value="10"/>
              <pattern id="shadowed">
                <let name="limit" value="50"/>
                <rule context="item">
                  <assert test="number(@v) &lt;= $limit">Shadowed limit exceeded.</assert>
                </rule>
              </pattern>
              <pattern id="uses-runtime">
                <rule context="item">
                  <assert test="number(@v) &lt;= $limit">Runtime limit exceeded.</assert>
                </rule>
              </pattern>
            </schema>
            """;

        var validator = new Validator();
        validator.AddSchema(new StringReader(sch));

        // Runtime limit = 20: item @v=30 passes shadowed pattern (<=50) but fails uses-runtime (<=20).
        var ex = Xunit.Assert.Throws<ValidationException>(() =>
            validator.Validate(
                new StringReader("<item v='30'/>"),
                new Dictionary<string, object?> { ["limit"] = 20 }));

        Xunit.Assert.Contains("Runtime limit exceeded", ex.Message);
        Xunit.Assert.DoesNotContain("Shadowed limit exceeded", ex.Message);
    }

    [Fact]
    public void Validate_LegacyNamespaceParam_WorksAtRuntime()
    {
        const string sch = """
            <schema xmlns="http://www.ascc.net/xml/schematron">
              <param name="expected"/>
              <pattern name="LegacyParam">
                <rule context="item">
                  <assert test="@name = $expected">Expected <value-of select="$expected"/>.</assert>
                </rule>
              </pattern>
            </schema>
            """;

        var validator = new Validator();
        validator.AddSchema(new StringReader(sch));

        validator.Validate(
            new StringReader("<item name='widget'/>"),
            new Dictionary<string, object?> { ["expected"] = "widget" });
    }
}
