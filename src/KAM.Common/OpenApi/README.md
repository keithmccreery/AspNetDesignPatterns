# OpenApi

The OpenAPI document + [Scalar](https://scalar.com) UI, with a JWT bearer security scheme so
the "Authorize" box appears.

The document *generator* is registered in `Program.cs` by
`AddApiVersioning().AddApiExplorer().AddOpenApi(...)` — the versioning-aware `AddOpenApi`
produces **one document per API version** and supersedes a bare `services.AddOpenApi()`
(analyzer `AV0029`). This folder is the serving side plus the security-scheme transformer.

## Files

| File | Type | Purpose |
|---|---|---|
| `OpenApiExtensions.cs` → `MapApiReference(app, title, theme)` | `WebApplication` extension | `MapOpenApi().WithDocumentPerVersion()` serves `/openapi/v1.json` (and `/v2.json`, …) **outside Production**. In Development, `MapScalarApiReference()` also serves the UI at `/scalar`, titled `title` and colored `theme` (a Scalar theme name, e.g. `"Mars"` — a string, not `Scalar.AspNetCore.ScalarTheme`, so a caller never needs a `PackageReference` to Scalar just to pick one; an unrecognized name falls back to `ScalarTheme.Default`). Both routes are explicitly `.AllowAnonymous()`. |
| `OpenApiExtensions.cs` → `BearerSecuritySchemeTransformer` | `IOpenApiDocumentTransformer` | Adds an HTTP `bearer` / `JSON Web Token` security scheme to `components.securitySchemes["Bearer"]` and a document-wide security requirement referencing it. Registered with `.AddOpenApi(options => options.AddBearerSecurityScheme())`, so the app never names the internal transformer. |
| `StronglyTypedIdSchemaTransformer.cs`, via `options.AddStronglyTypedIds(typeof(BookId), …)` | `IOpenApiSchemaTransformer` | Documents strongly typed ids (`readonly record struct BookId(int Value)`) as their underlying value, the way they serialize, instead of as an object with a `Value` property. See [Strongly typed ids](#strongly-typed-ids). |

## Why the document is Production-gated

The document is anonymous by necessity (an API doc behind a login isn't very useful) and it
lists every route plus the auth scheme description. Fine for a reference app; the
conservative default for a real API is to not publish your full surface to the internet.
Remove the `IsProduction` check in `MapApiReference` if your API doc is meant to be public —
that's a product decision, not a security requirement either way.

## Why `title`/`theme` are parameters, not baked in

An earlier version hardcoded `"AspNetDesignPatterns API"` and `ScalarTheme.Mars` here — exactly
the failure mode this library's own README warns against: a reusable component carrying the
sample app's identity one layer down from where it's supposed to stop. `Program.cs` now passes
its own branding in; this library has none of its own to lend the UI.

## Usage

```csharp
// Program.cs
builder.Services
    .AddApiVersioning(/* … */)
    .AddApiExplorer(/* 'v'V, SubstituteApiVersionInUrl */)
    .AddOpenApi(options => options.AddBearerSecurityScheme());

WebApplication app = builder.Build();
app.MapApiReference(title: "AspNetDesignPatterns API", theme: "Mars");   // /openapi/v1.json (outside Production) + /scalar (Development)
```

- Scalar UI: `http://localhost:5139/scalar`
- Raw document: `http://localhost:5139/openapi/v1.json`

## Strongly typed ids

A strongly typed id serializes as its value (`7`, not `{ "value": 7 }`), but the OpenAPI
generator only sees a struct with a `Value` property, so without help it documents a shape that
never appears on the wire. `AddStronglyTypedIds` fixes that for the types you list:

```csharp
// In the slice that owns the ids (an IDependency module): every API version's document.
services.ConfigureAll<OpenApiOptions>(options => options.AddStronglyTypedIds(typeof(BookId), typeof(LoanId)));
```

- **Listed explicitly**, not found through a marker interface, so the id types don't depend on
  this library.
- **The format comes from `Value`'s type:** `int` → `integer`/`int32`, `long` → `integer`/`int64`,
  `Guid` → `string`/`uuid`, `string` → `string`. Nullable ids are documented like the id.
- **Anything else fails at startup** (`ArgumentException` when the transformer is built), rather
  than being documented wrongly.

## Tests

- `tests/KAM.Common.Tests/OpenApi/BearerSecuritySchemeTransformerTests.cs` — the transformer adds the
  bearer scheme to `components` and a document-wide security requirement referencing it.
- `tests/KAM.Common.Tests/OpenApi/StronglyTypedIdSchemaTransformerTests.cs` — each supported
  `Value` type gets its schema type and format with the wrapper's properties removed; a nullable
  id like the id; other types untouched; an unsupported or `Value`-less type rejected when built.
- `tests/KAM.Common.Tests/OpenApi/OpenApiExposureTests.cs` — `MapApiReference` serves the document
  outside Production and hides it in Production; serves Scalar only in Development; accepts a
  caller-supplied title/theme; an unrecognized theme name falls back instead of throwing. Built
  against a real (unstarted) `WebApplication` per environment, since this is invisible to
  NetArchTest's type-level rules.

`MapApiReference` end-to-end against the real app (document returns 200 in the
Development-hosted test factory) is covered incidentally by `tests/…/Integration`.
