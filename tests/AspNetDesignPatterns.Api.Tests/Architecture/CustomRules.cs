using Mono.Cecil;
using Mono.Cecil.Cil;

using NetArchTest.Rules;

namespace AspNetDesignPatterns.Api.Tests.Architecture;

/// <summary>
/// NetArchTest ships type-level predicates; these <see cref="ICustomRule"/> implementations
/// reach into method signatures and IL to express the two rules that are about
/// <em>behaviour</em>, not structure.
/// </summary>
internal static class CustomRules
{
    /// <summary>Every public instance method returns <c>Result</c> / <c>Result&lt;T&gt;</c> (optionally wrapped in a task).</summary>
    public static ICustomRule ReturnResult { get; } = new ReturnsResultRule();

    /// <summary>
    /// The type contains no <c>throw new …</c>. Only a <c>throw</c> of a freshly constructed object
    /// counts: a bare <c>throw;</c> is a different opcode, and the compiler's own lowering of
    /// <c>await using</c> and of <c>await</c> inside a <c>catch</c> rethrows a captured exception
    /// with a plain <c>throw</c> that no source line wrote.
    /// </summary>
    public static ICustomRule NeverThrow { get; } = new DoesNotThrowRule();

    /// <summary>
    /// The type references a production type whose name ends in <c>Service</c>, <c>Client</c> or
    /// <c>Repository</c> — the layers below a handler.
    /// </summary>
    public static ICustomRule DependsOnALayerBelowTheHandler { get; } = new ReferencesTypeRule((_, reference) =>
        IsProductionTypeNamed(reference, "Service", "Client", "Repository"));

    /// <summary>
    /// The type references the gateway layer: a production type whose name ends in <c>Client</c>
    /// or <c>Repository</c>, or anything in <c>KAM.Common.Database</c> (<c>IUnitOfWork</c>,
    /// <c>IDbConnectionFactory</c>) — what only a service, or the gateway itself, should touch.
    /// </summary>
    public static ICustomRule DependsOnTheGatewayLayer { get; } = new ReferencesTypeRule((_, reference) =>
        IsProductionTypeNamed(reference, "Client", "Repository")
        || string.Equals(reference.Namespace, "KAM.Common.Database", StringComparison.Ordinal));

    /// <summary>
    /// The type references the API contract: a production type whose name ends in <c>Request</c>
    /// or <c>Response</c> — what only an endpoint, a handler, a pipeline step or the contract itself
    /// should know about.
    /// </summary>
    public static ICustomRule DependsOnTheApiContract { get; } = new ReferencesTypeRule((_, reference) =>
        IsProductionTypeNamed(reference, "Request", "Response"));

    /// <summary>
    /// The type reaches into a gateway sub-folder (<c>…Features.&lt;Name&gt;.Services.&lt;Gateway&gt;</c>)
    /// from outside it, other than from that slice's <c>Services/</c> root — the service is the only
    /// way in. A sibling gateway sub-folder counts as outside too.
    /// </summary>
    public static ICustomRule ReachesIntoAGatewayFromOutsideItsService { get; } = new ReferencesTypeRule((type, reference) =>
        GatewayFolderOf(NamespaceOf(reference)) is { } gatewayFolder
        && NamespaceOf(type) is var ownNamespace
        && !string.Equals(ownNamespace, ServicesRootOf(gatewayFolder), StringComparison.Ordinal)
        && !IsSameOrNestedNamespace(ownNamespace, gatewayFolder));

    /// <summary>
    /// The type references more than one gateway: distinct production <c>…Client</c> or
    /// <c>…Repository</c> types, counting an interface and its implementation
    /// (<c>ILibraryRepository</c> / <c>LibraryRepository</c>) as one.
    /// </summary>
    public static ICustomRule UsesMoreThanOneGateway { get; } = new UsesMoreThanOneGatewayRule();

    private sealed class ReturnsResultRule : ICustomRule
    {
        public bool MeetsRule(TypeDefinition type) =>
            type.Methods.Where(IsPublicBehaviourMethod).All(method => ReturnsResult(method.ReturnType));

        private static bool IsPublicBehaviourMethod(MethodDefinition method) =>
            method is { IsPublic: true, IsStatic: false, IsConstructor: false, IsGetter: false, IsSetter: false, IsSpecialName: false }
            && !IsCompilerGenerated(method);

        private static bool ReturnsResult(TypeReference returnType)
        {
            if (returnType.Name is "Result" or "Result`1")
            {
                return true;
            }

            return returnType is GenericInstanceType { ElementType.Name: "Task`1" or "ValueTask`1" } task
                && ReturnsResult(task.GenericArguments[0]);
        }
    }

    private sealed class DoesNotThrowRule : ICustomRule
    {
        public bool MeetsRule(TypeDefinition type)
        {
            IEnumerable<MethodDefinition> ownMethods = type.Methods.Where(m => m.HasBody && !IsCompilerGenerated(m));
            IEnumerable<MethodDefinition> stateMachineMethods = type.NestedTypes
                .Where(IsCompilerGenerated)
                .SelectMany(nested => nested.Methods)
                .Where(m => m.HasBody);

            return ownMethods.Concat(stateMachineMethods)
                .SelectMany(method => method.Body.Instructions)
                .All(instruction => !(instruction.OpCode == OpCodes.Throw && instruction.Previous?.OpCode == OpCodes.Newobj));
        }
    }

    private static bool IsProductionTypeNamed(TypeReference reference, params string[] suffixes) =>
        reference.FullName.StartsWith(ArchitectureRules.RootNamespace, StringComparison.Ordinal)
        && suffixes.Any(suffix => reference.Name.EndsWith(suffix, StringComparison.Ordinal));

    /// <summary>
    /// Met when the type (or its compiler-generated helpers) references a type matching the
    /// predicate, which is given the referencing type and the referenced one.
    /// </summary>
    private sealed class ReferencesTypeRule : ICustomRule
    {
        private readonly Func<TypeDefinition, TypeReference, bool> _matches;

        public ReferencesTypeRule(Func<TypeDefinition, TypeReference, bool> matches) => _matches = matches;

        public bool MeetsRule(TypeDefinition type) => AllReferencedTypes(type).Any(reference => _matches(type, reference));
    }

    private sealed class UsesMoreThanOneGatewayRule : ICustomRule
    {
        public bool MeetsRule(TypeDefinition type) => AllReferencedTypes(type)
            .Where(reference => IsProductionTypeNamed(reference, "Client", "Repository"))
            .Select(reference => GatewayName(reference.Name))
            .Distinct(StringComparer.Ordinal)
            .Skip(1)
            .Any();

        // ILibraryRepository and LibraryRepository are one gateway, not two.
        private static string GatewayName(string typeName) =>
            typeName.Length > 1 && typeName[0] == 'I' && char.IsUpper(typeName[1]) ? typeName[1..] : typeName;
    }

    // Matches "…Features.<Name>.Services.<Gateway>" and returns that prefix; null when the
    // namespace isn't inside a gateway sub-folder.
    private static string? GatewayFolderOf(string ns)
    {
        string prefix = ArchitectureRules.FeaturesNamespace + ".";
        if (!ns.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        string[] parts = ns[prefix.Length..].Split('.');
        return parts.Length >= 3 && string.Equals(parts[1], "Services", StringComparison.Ordinal)
            ? prefix + string.Join('.', parts.Take(3))
            : null;
    }

    private static string ServicesRootOf(string gatewayFolder) => gatewayFolder[..gatewayFolder.LastIndexOf('.')];

    private static bool IsSameOrNestedNamespace(string ns, string parent) =>
        string.Equals(ns, parent, StringComparison.Ordinal) || ns.StartsWith(parent + ".", StringComparison.Ordinal);

    // A nested type's own Namespace is empty in Cecil; its outermost declaring type's isn't.
    private static string NamespaceOf(TypeReference type)
    {
        while (type.DeclaringType is not null)
        {
            type = type.DeclaringType;
        }

        return type.Namespace;
    }

    private static IEnumerable<TypeReference> AllReferencedTypes(TypeDefinition type) =>
        new[] { type }.Concat(type.NestedTypes.Where(IsCompilerGenerated)).SelectMany(ReferencedTypes);

    private static IEnumerable<TypeReference> ReferencedTypes(TypeDefinition type)
    {
        IEnumerable<TypeReference> fromFields = type.Fields.Select(field => field.FieldType);

        IEnumerable<TypeReference> fromSignatures = type.Methods.SelectMany(method =>
            method.Parameters.Select(p => p.ParameterType).Append(method.ReturnType));

        IEnumerable<TypeReference> fromBodies = type.Methods
            .Where(method => method.HasBody)
            .SelectMany(method => method.Body.Instructions)
            .Select(instruction => instruction.Operand switch
            {
                MethodReference method => method.DeclaringType,
                FieldReference field => field.DeclaringType,
                TypeReference typeReference => typeReference,
                _ => null,
            })
            .OfType<TypeReference>();

        return fromFields.Concat(fromSignatures).Concat(fromBodies).SelectMany(Flatten);
    }

    private static IEnumerable<TypeReference> Flatten(TypeReference reference)
    {
        yield return reference;

        if (reference is GenericInstanceType generic)
        {
            foreach (TypeReference argument in generic.GenericArguments.SelectMany(Flatten))
            {
                yield return argument;
            }
        }
    }

    private static bool IsCompilerGenerated(ICustomAttributeProvider member) =>
        member.CustomAttributes.Any(attribute =>
            attribute.AttributeType.Name == nameof(System.Runtime.CompilerServices.CompilerGeneratedAttribute));
}
