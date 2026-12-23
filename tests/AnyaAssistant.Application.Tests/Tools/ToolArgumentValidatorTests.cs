using AnyaAssistant.Application.Tools;
using Xunit;

namespace AnyaAssistant.Application.Tests.Tools;

public sealed class ToolArgumentValidatorTests
{
    [Fact]
    public void Validate_ValidArgumentsWithAllConstraints_Passes()
    {
        const string schema = """
            {
              "type": "object",
              "properties": {
                "name": { "type": "string", "minLength": 2, "maxLength": 5 },
                "count": { "type": "integer", "minimum": 1, "maximum": 10 },
                "mode": { "type": "string", "enum": ["red", "green"] },
                "enabled": { "type": "boolean" }
              },
              "required": ["name"],
              "additionalProperties": false
            }
            """;

        ToolArgumentValidator.Validate(
            """{"name":"abc","count":5,"mode":"green","enabled":true}""",
            schema);
    }

    [Fact]
    public void Validate_MissingRequiredField_NamesField()
    {
        const string schema = """
            {"type":"object","properties":{"name":{"type":"string"}},"required":["name"]}
            """;

        var error = AssertInvalid("{}", schema);

        Assert.Contains("name", error.Message);
    }

    [Fact]
    public void Validate_AllSupportedTypes_RejectWrongKind()
    {
        (string Type, string Good, string Bad)[] cases =
        [
            ("string", """{"v":"x"}""", """{"v":1}"""),
            ("boolean", """{"v":true}""", """{"v":"true"}"""),
            ("integer", """{"v":1}""", """{"v":1.5}"""),
            ("number", """{"v":1.5}""", """{"v":"x"}"""),
            ("object", """{"v":{}}""", """{"v":[]}"""),
            ("array", """{"v":[1]}""", """{"v":{}}""")
        ];

        foreach (var (type, good, bad) in cases)
        {
            string schema = """
                {"type":"object","properties":{"v":{"type":"TYPE"}}}
                """.Replace("TYPE", type, StringComparison.Ordinal);

            ToolArgumentValidator.Validate(good, schema);
            var error = AssertInvalid(bad, schema);
            Assert.Contains("v", error.Message);
        }
    }

    [Fact]
    public void Validate_StringLengthConstraints_RejectOutOfRange()
    {
        const string schema = """
            {"type":"object","properties":{"name":{"type":"string","minLength":3,"maxLength":5}}}
            """;

        Assert.Contains("name", AssertInvalid("""{"name":"ab"}""", schema).Message);
        Assert.Contains("name", AssertInvalid("""{"name":"abcdef"}""", schema).Message);
        ToolArgumentValidator.Validate("""{"name":"abcd"}""", schema);
    }

    [Fact]
    public void Validate_NumberRangeConstraints_RejectOutOfRange()
    {
        const string schema = """
            {"type":"object","properties":{"count":{"type":"number","minimum":1,"maximum":10}}}
            """;

        Assert.Contains("count", AssertInvalid("""{"count":0}""", schema).Message);
        Assert.Contains("count", AssertInvalid("""{"count":11}""", schema).Message);
        ToolArgumentValidator.Validate("""{"count":9.5}""", schema);
    }

    [Fact]
    public void Validate_EnumConstraint_RejectsUnknownValue()
    {
        const string schema = """
            {"type":"object","properties":{"color":{"type":"string","enum":["red","green"]}}}
            """;

        Assert.Contains("color", AssertInvalid("""{"color":"blue"}""", schema).Message);
        ToolArgumentValidator.Validate("""{"color":"green"}""", schema);
    }

    [Fact]
    public void Validate_AdditionalPropertiesFalse_RejectsUnknownFieldByName()
    {
        const string schema = """
            {"type":"object","properties":{"name":{"type":"string"}},"additionalProperties":false}
            """;

        var error = AssertInvalid("""{"name":"ok","extra":1}""", schema);

        Assert.Contains("extra", error.Message);
    }

    [Fact]
    public void Validate_MalformedOrNonObjectArguments_ThrowsArgumentException()
    {
        const string schema = """{"type":"object","properties":{}}""";

        AssertInvalid("not json", schema);
        AssertInvalid("[]", schema);
    }

    private static ArgumentException AssertInvalid(string arguments, string schema) =>
        Assert.Throws<ArgumentException>(
            () => ToolArgumentValidator.Validate(arguments, schema));
}
