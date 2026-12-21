using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace KAM.Common.OpenApi;

/// <summary>
/// Documents strongly typed ids as what they are on the wire: their underlying value, not the
/// wrapper. A <c>readonly record struct BookId(int Value)</c> serializes as <c>7</c>, but the
/// OpenAPI generator sees a struct with a <c>Value</c> property and would describe
/// <c>{ "value": 7 }</c>, a shape that never appears in a request or response. Applied through
/// <see cref="OpenApiExtensions.AddStronglyTypedIds"/>.
/// </summary>
/// <remarks>
/// The id types are listed explicitly rather than found through a marker interface, so an id
/// type needn't depend on this library. The schema comes from each type's <c>Value</c> property:
/// <c>int</c> → integer/int32, <c>long</c> → integer/int64, <c>Guid</c> → string/uuid,
/// <c>string</c> → string. Anything else is rejected when the transformer is built, at startup,
/// rather than documented wrongly.
/// </remarks>
internal sealed class StronglyTypedIdSchemaTransformer : IOpenApiSchemaTransformer
{
    private readonly Dictionary<Type, (JsonSchemaType Type, string? Format)> _schemas;

    public StronglyTypedIdSchemaTransformer(IEnumerable<Type> idTypes)
    {
        ArgumentNullException.ThrowIfNull(idTypes);
        _schemas = idTypes.ToDictionary(type => type, SchemaFor);
    }

    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        Type type = context.JsonTypeInfo.Type;
        if (_schemas.TryGetValue(Nullable.GetUnderlyingType(type) ?? type, out (JsonSchemaType Type, string? Format) wire))
        {
            schema.Type = wire.Type;
            schema.Format = wire.Format;
            schema.Properties?.Clear();
            schema.Required?.Clear();
        }

        return Task.CompletedTask;
    }

    private static (JsonSchemaType Type, string? Format) SchemaFor(Type idType)
    {
        Type? valueType = idType.GetProperty("Value")?.PropertyType;

        return valueType switch
        {
            null => throw new ArgumentException($"{idType.Name} has no public Value property to document it by.", nameof(idType)),
            _ when valueType == typeof(int) => (JsonSchemaType.Integer, "int32"),
            _ when valueType == typeof(long) => (JsonSchemaType.Integer, "int64"),
            _ when valueType == typeof(Guid) => (JsonSchemaType.String, "uuid"),
            _ when valueType == typeof(string) => (JsonSchemaType.String, null),
            _ => throw new ArgumentException(
                $"{idType.Name}.Value is a {valueType.Name}; only int, long, Guid and string ids are supported.",
                nameof(idType)),
        };
    }
}
