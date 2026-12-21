using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using KAM.Common.OpenApi;

using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace KAM.Common.Tests.OpenApi;

[TestFixture]
public class StronglyTypedIdSchemaTransformerTests
{
    private static readonly StronglyTypedIdSchemaTransformer Transformer =
        new([typeof(IntId), typeof(LongId), typeof(GuidId), typeof(StringId)]);

    // What the generator produces for an id before the transformer runs: an object with a Value.
    private static OpenApiSchema WrapperSchema() => new()
    {
        Type = JsonSchemaType.Object,
        Properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal) { ["value"] = new OpenApiSchema() },
        Required = new HashSet<string>(StringComparer.Ordinal) { "value" },
    };

    private static OpenApiSchemaTransformerContext ContextFor(Type type) => new()
    {
        DocumentName = "v1",
        JsonTypeInfo = JsonTypeInfo.CreateJsonTypeInfo(type, JsonSerializerOptions.Default),
        JsonPropertyInfo = null,
        ParameterDescription = null,
        ApplicationServices = new ServiceCollection().BuildServiceProvider(),
    };

    [TestCase(typeof(IntId), JsonSchemaType.Integer, "int32")]
    [TestCase(typeof(LongId), JsonSchemaType.Integer, "int64")]
    [TestCase(typeof(GuidId), JsonSchemaType.String, "uuid")]
    [TestCase(typeof(StringId), JsonSchemaType.String, null)]
    public async Task Documents_an_id_as_its_Value_type(Type idType, JsonSchemaType expectedType, string? expectedFormat)
    {
        // Arrange
        OpenApiSchema schema = WrapperSchema();

        // Act
        await Transformer.TransformAsync(schema, ContextFor(idType), CancellationToken.None);

        // Assert
        using (new AssertionScope())
        {
            schema.Type.Should().Be(expectedType);
            schema.Format.Should().Be(expectedFormat);
            schema.Properties.Should().BeEmpty("the wire carries the bare value, not an object");
            schema.Required.Should().BeEmpty();
        }
    }

    [Test]
    public async Task Documents_a_nullable_id_like_the_id()
    {
        // Arrange
        OpenApiSchema schema = WrapperSchema();

        // Act
        await Transformer.TransformAsync(schema, ContextFor(typeof(IntId?)), CancellationToken.None);

        // Assert
        using (new AssertionScope())
        {
            schema.Type.Should().Be(JsonSchemaType.Integer);
            schema.Format.Should().Be("int32");
        }
    }

    [Test]
    public async Task Leaves_every_other_type_alone()
    {
        // Arrange
        OpenApiSchema schema = WrapperSchema();

        // Act
        await Transformer.TransformAsync(schema, ContextFor(typeof(NotAnId)), CancellationToken.None);

        // Assert
        using (new AssertionScope())
        {
            schema.Type.Should().Be(JsonSchemaType.Object);
            schema.Properties.Should().ContainKey("value");
        }
    }

    [TestCase(typeof(NotAnId), "no public Value property")]
    [TestCase(typeof(DecimalId), "only int, long, Guid and string ids are supported")]
    public void Rejects_a_type_it_cannot_document_when_it_is_built(Type idType, string reason)
    {
        // Arrange & Act
        Func<StronglyTypedIdSchemaTransformer> act = () => new StronglyTypedIdSchemaTransformer([idType]);

        // Assert
        act.Should().Throw<ArgumentException>().WithMessage($"*{reason}*");
    }

    internal readonly record struct IntId(int Value);

    internal readonly record struct LongId(long Value);

    internal readonly record struct GuidId(Guid Value);

    internal readonly record struct StringId(string Value);

    internal readonly record struct DecimalId(decimal Value);

    internal sealed record NotAnId(string Name);
}
