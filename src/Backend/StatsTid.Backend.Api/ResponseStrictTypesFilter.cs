using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace StatsTid.Backend.Api;

/// <summary>
/// S113 / TASK-11300 (PAT-012 strict-types phase) — makes the RESPONSE side of the committed
/// OpenAPI spec strict, with ZERO wire-byte change (PAT-010): pure spec metadata.
///
/// <para><b>What it does (document-filter half).</b> Computes the <b>response-reachable schema
/// closure</b> — every schema <c>$ref</c>'d from any operation's 2xx response content, transitively
/// closed over <c>components/schemas</c> (nested object refs, array <c>items</c>, dictionary
/// <c>additionalProperties</c>, allOf/anyOf/oneOf). For each closure schema it sets
/// <c>required</c> = ALL of its properties EXCEPT any property whose CLR member carries
/// <c>[JsonIgnore(Condition = WhenWritingNull/WhenWritingDefault)]</c>. It also reads
/// <c>[AllowedValues(...)]</c> (System.ComponentModel.DataAnnotations) off closure members and
/// emits <c>enum: [...]</c> on that property's schema — Swashbuckle's validation-attribute mapping
/// has no AllowedValues case, so it is read explicitly here.</para>
///
/// <para><b>Why required=all-members is TRUTHFUL, not aspirational.</b> The minimal-API runtime
/// serializer runs on the <c>JsonSerializerDefaults.Web</c> defaults with NO
/// <c>DefaultIgnoreCondition</c> override (verified at Program.cs — no JSON options are configured
/// for the runtime): it null-emits every record member, so every closure member is
/// ALWAYS present on the wire (empirically confirmed against all 26 real per-route responses in
/// S112). Nullable members stay <c>nullable: true</c> AND become required — "always present,
/// possibly JSON null" → the generated TS is <c>T | null</c>, non-optional. The conditional-ignore
/// exception is DEFENSIVE: zero such members exist in today's 28-schema closure, but
/// <c>SharedKernel/Models/VacationSettlementSnapshot.cs</c> carries
/// <c>[JsonIgnore(WhenWritingNull/WhenWritingDefault)]</c> ×4 and WILL enter the closure at the
/// payroll retrofit pass — a conditionally-ignored member can be ABSENT from the wire and must
/// never be claimed required.</para>
///
/// <para><b>The nullable-complex wrapper (S117 — the S113 nullable-$ref escalation FIRED).</b> A
/// CLR-nullable COMPLEX member generates from Swashbuckle as a BARE <c>$ref</c>
/// (an <see cref="OpenApiSchemaReference"/>) — OpenAPI 3.0 forbids a sibling <c>nullable</c> on
/// <c>$ref</c>, and Swashbuckle records no nullability on a reference. S113 handled this
/// conservatively by EXCLUDING such members from <c>required</c> (the generated
/// TS stayed <c>member?: T</c>, consumed via FE Omit/normalization scaffolding), with a numbered
/// escalation trigger: at 3+ members, do the truthful emission. S117's settlement retrofit would
/// have created the 3rd member (<c>SettlementReversalResponse.Successor</c>), so the escalation
/// fired: this filter now REPLACES every CLR-nullable complex member's property schema with the
/// OAS-3.0.3-legal nullable-complex form — <c>type: object</c> + <c>allOf: [$ref]</c> +
/// <c>nullable: true</c> — AND includes it in <c>required</c> ("always present, possibly JSON
/// null", exactly like nullable scalars). <c>openapi-typescript@7.13.0</c> renders the wrapper as
/// <c>T | null</c>, non-optional (empirically verified, S117 Step-4). The resolution side of the
/// coordinated change lives in the SpecRuntimeMatcher's <c>Deref</c>: it resolves
/// THROUGH the wrapper (so inner required/enum fidelity recurses) and REDs a bare-<c>$ref</c>
/// member serving null — truthful nullability on a complex member ALWAYS carries the wrapper now.
/// Retro-applied to the 2 pre-existing residual members (<c>RosterEmployeeRow.OutgoingVikar</c>,
/// <c>ActiveVikarResponse.ActiveVikar</c>) — the nullable-$ref residual class is CLOSED (0 members).</para>
///
/// <para><b>The nullable-ITEMS sibling (S120 — instance #1 fixed at FIRST firing).</b> The array-ITEMS
/// position needs the same care: a collection member with a CLR-nullable ELEMENT type (e.g.
/// <c>IReadOnlyList&lt;decimal?&gt;</c>) must carry <c>nullable: true</c> on its <c>items</c>, and
/// Swashbuckle does not mark a nullable REFERENCE-type element (<c>string?</c>, a nullable record) at
/// all — the items-position sibling of the nullable-$ref class above.
/// Instance #1 = <c>YearOverviewCategory.Saldo</c>: the year-overview empty-config branch serves an
/// ALL-null 12-array (<c>new decimal?[12]</c>), and the S120 ruling-#2 runtime pin
/// (<c>S120BalanceSpecRuntimeTests.YearOverview_EmptyConfigCategoryRows_CarrySettlementNull_Ruling2DeltaPin</c>)
/// honestly REDs on a never-null items claim ("schema type 'number' but runtime kind
/// 'Null'"). Unlike S113's numbered deferral of the nullable-$ref class, this class is fixed at its
/// FIRST firing — a live runtime pin REDs on it, so deferral would mean a standing red. The fix is
/// GENERIC, spec-metadata only (zero wire bytes): for every closure member whose property schema is
/// an INLINE array (<c>type: array</c> with inline <c>items</c>, not a bare $ref — a $ref'd member
/// schema is a component processed on its own closure pass), the CLR ELEMENT type is resolved
/// (array element info, or the single generic argument for IEnumerable&lt;T&gt;/IReadOnlyList&lt;T&gt;/
/// List&lt;T&gt; etc., via <see cref="NullabilityInfoContext"/>) and, when the element is
/// CLR-nullable: scalar element → <c>items.nullable: true</c> (idempotent where Swashbuckle already
/// marked a nullable value-type element); complex ($ref) element → the S117
/// <see cref="WrapAsNullableComplex"/> wrapper replaces the items schema (DEFENSIVE generality —
/// repo-wide blast radius today is exactly ONE member, Saldo, and ZERO nullable-element COMPLEX
/// collections exist; verified by grep across Contracts/ and Endpoints/). Nested arrays are
/// DESCENDED through the Items chain, each level carrying its own element's nullability.
/// FAIL-CONSERVATIVE: an unresolvable element type leaves the items schema untouched.
/// <c>openapi-typescript</c> renders the items flag as <c>(number | null)[]</c>, non-optional.</para>
///
/// <para><b>How nullability is expressed in the object model.</b> Microsoft.OpenApi 2.x has no
/// <c>nullable</c> property: nullability is the <see cref="JsonSchemaType.Null"/> flag on
/// <see cref="OpenApiSchema.Type"/>, which the OpenAPI 3.0 serializer writes as the concrete
/// <c>type</c> plus <c>nullable: true</c>. The document is serialized as OpenAPI 3.0
/// (<see cref="OpenApiSpecGenerator"/>), so the emitted keywords are the 3.0 ones above.</para>
///
/// <para><b>What it does NOT touch.</b> Schemas outside the closure (today: all 58 request DTO
/// schemas) are byte-UNTOUCHED — their <c>required</c> arrays are the C#-<c>required</c>-keyword
/// binder-enforced truth Swashbuckle already emits, a DIFFERENT (request-validation) semantic this
/// filter must not overwrite or extend.</para>
///
/// <para><b>OVERLAP POLICY</b> (a schema reachable from BOTH a requestBody and a 2xx response —
/// DISJOINT today, so this is a documented policy, not exercised code-path behavior): the
/// response-truth <c>required</c> APPLIES (the schema is in the closure, so it is processed like
/// any other closure schema). Rationale: (1) serialization truth dominates — on the response side
/// "required = every non-conditionally-ignored member" is a FACT of the null-emitting serializer,
/// not a claim; (2) the request side loses nothing — its binder-enforced <c>required</c> members
/// (the C# <c>required</c> subset) are necessarily a SUBSET of all-members, so no binder-enforced
/// member is dropped, and the request contract only ever TIGHTENS; (3) the tradeoff accepted: the
/// generated TS request type for such a shared schema would demand members the binder does not
/// actually require — over-strict toward SENDING complete data, which fails safe (an FE compile
/// error, never a missing-field runtime surprise). The durable fix for a real overlap is splitting
/// the shared record into a request record and a response record (the PAT-012 paved road already
/// mandates named RESPONSE records, so an overlap is a smell to begin with).</para>
///
/// <para><b>How the schema→CLR mapping works (schema-filter half).</b> <c>required</c>/enum
/// decisions need the CLR member (attributes are not carried into <see cref="OpenApiSchema"/>), so
/// the SAME instance is registered as both an <see cref="ISchemaFilter"/> (runs per generated
/// schema; records schemaId → CLR type via
/// <see cref="SchemaRepository.TryLookupByType(Type, out OpenApiSchemaReference)"/>) and an
/// <see cref="IDocumentFilter"/> (runs once at the end, after every schema is generated, and
/// resolves each spec property back to its CLR <see cref="PropertyInfo"/> by the same camelCase
/// naming the generator uses). FAIL-CONSERVATIVE: an unresolvable CLR type or property is
/// SKIPPED (no required/enum emission for it) rather than guessed — the TASK-11302 filter tests +
/// the spec-inspection validation criteria (full required arrays on the closure) catch a silent
/// mapping regression loudly.</para>
/// </summary>
public sealed class ResponseStrictTypesFilter : ISchemaFilter, IDocumentFilter
{
    private readonly ConcurrentDictionary<string, Type> _clrTypeBySchemaId = new(StringComparer.Ordinal);

    /// <summary>Schema-filter half: record schemaId → CLR type for every registered (ref-able)
    /// schema. Inline member schemas (primitives etc.) are not registered and are skipped.</summary>
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type is null)
            return;

        if (context.SchemaRepository.TryLookupByType(context.Type, out var referenceSchema)
            && referenceSchema.Reference.Id is { Length: > 0 } schemaId)
        {
            _clrTypeBySchemaId[schemaId] = context.Type;
        }
    }

    /// <summary>Document-filter half: compute the response-reachable closure and apply
    /// required-strictness + AllowedValues enums to closure schemas ONLY.</summary>
    public void Apply(OpenApiDocument document, DocumentFilterContext context)
    {
        var schemas = document.Components?.Schemas;
        if (schemas is null || schemas.Count == 0)
            return;

        foreach (var schemaId in ComputeResponseReachableClosure(document, schemas))
        {
            // A component definition is a concrete OpenApiSchema (Swashbuckle's
            // SchemaRepository.AddDefinition takes one); only the concrete type is mutable.
            if (!schemas.TryGetValue(schemaId, out var definition) || definition is not OpenApiSchema schema)
                continue;
            if (schema.Properties is null || schema.Properties.Count == 0)
                continue;
            // Fail-conservative: no recorded CLR type → leave the schema untouched (see class doc).
            if (!_clrTypeBySchemaId.TryGetValue(schemaId, out var clrType))
                continue;

            // Swashbuckle's own request-side required arrays serialize alphabetically sorted
            // (see e.g. CreateUserRequest) — SortedSet keeps the committed spec's house style
            // and is deterministic across runs regardless of property-dictionary ordering.
            var required = new SortedSet<string>(StringComparer.Ordinal);

            var nullability = new NullabilityInfoContext();
            // Snapshot the entries: a wrapped member's dictionary VALUE is replaced in the loop.
            foreach (var (propertyName, propertySchema) in schema.Properties.ToList())
            {
                var member = ResolveClrProperty(clrType, propertyName);
                if (member is null)
                    continue; // fail-conservative: unmappable property → not claimed required

                var emitted = propertySchema;
                if (!IsConditionallyIgnored(member))
                {
                    // S117 — a CLR-nullable COMPLEX member (a bare $ref, which cannot carry a
                    // sibling nullable in OpenAPI 3.0) is replaced by the legal nullable-complex
                    // WRAPPER (type: object + allOf: [$ref] + nullable: true) so it can be claimed
                    // required TRUTHFULLY ("always present, possibly JSON null" — the null-emitting
                    // serializer fact, same as nullable scalars). The replacement keeps the
                    // property's position in the dictionary. See the class doc.
                    if (propertySchema is OpenApiSchemaReference reference && IsNullableMember(member, nullability))
                    {
                        emitted = WrapAsNullableComplex(reference);
                        schema.Properties[propertyName] = emitted;
                    }
                    required.Add(propertyName);
                }

                // S120 — the nullable-ITEMS sibling: an INLINE array member whose CLR ELEMENT type
                // is nullable must say so on its items schema. A bare-$ref member schema never
                // enters here (it is an OpenApiSchemaReference, processed as a component on its own
                // closure pass). See the class doc.
                if (emitted is OpenApiSchema { Items: not null } arraySchema && IsArray(arraySchema))
                {
                    ApplyElementNullability(arraySchema, nullability.Create(member));
                }

                // [AllowedValues] → enum. Read explicitly (no native mapping). Emitted ONLY inside
                // the closure by construction — a mistakenly-attributed request DTO member can never
                // leak an enum into a request schema through this filter. A reference cannot carry
                // a sibling keyword, so only an inline (concrete) member schema receives it.
                if (member.GetCustomAttribute<AllowedValuesAttribute>() is { } allowed
                    && emitted is OpenApiSchema enumTarget)
                {
                    enumTarget.Enum = allowed.Values
                        .OfType<string>()
                        .Select(v => (JsonNode)JsonValue.Create(v))
                        .ToList();
                }
            }

            if (required.Count > 0)
                schema.Required = required;
        }
    }

    /// <summary>Every components-schema id reachable from any operation's 2xx response content,
    /// transitively closed over nested refs (self-referential schemas — e.g. ForestUnitNode.children
    /// — terminate via the visited set).</summary>
    private static IReadOnlyCollection<string> ComputeResponseReachableClosure(
        OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        var roots = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pathItem in document.Paths.Values)
        {
            if (pathItem.Operations is null)
                continue;
            foreach (var operation in pathItem.Operations.Values)
            {
                if (operation.Responses is null)
                    continue;
                foreach (var (statusCode, response) in operation.Responses)
                {
                    // "200", "201", … and the "2XX" range form all start with '2'.
                    if (statusCode.Length == 0 || statusCode[0] != '2')
                        continue;
                    if (response.Content is null)
                        continue;
                    foreach (var mediaType in response.Content.Values)
                        CollectRefs(mediaType.Schema, roots);
                }
            }
        }

        var closure = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>(roots);
        while (pending.Count > 0)
        {
            var schemaId = pending.Pop();
            if (!closure.Add(schemaId))
                continue;
            if (!schemas.TryGetValue(schemaId, out var definition))
                continue;

            var nested = new HashSet<string>(StringComparer.Ordinal);
            CollectChildRefs(definition, nested);
            foreach (var nestedId in nested)
            {
                if (!closure.Contains(nestedId))
                    pending.Push(nestedId);
            }
        }
        return closure;
    }

    /// <summary>A $ref node is a LEAF here (its definition is walked from components by the closure
    /// loop, which is what makes self-reference terminate); an inline node recurses into its
    /// children. A reference is never walked through: its read-only members proxy to the resolved
    /// target, which the closure loop reaches by id instead.</summary>
    private static void CollectRefs(IOpenApiSchema? schema, ISet<string> into)
    {
        if (schema is null)
            return;
        if (schema is OpenApiSchemaReference reference)
        {
            if (reference.Reference.Id is { Length: > 0 } id)
                into.Add(id);
            return;
        }
        CollectChildRefs(schema, into);
    }

    /// <summary>Walk every child position that can carry a schema ref: array items, dictionary
    /// values (additionalProperties), object properties, and the composition keywords.</summary>
    private static void CollectChildRefs(IOpenApiSchema schema, ISet<string> into)
    {
        CollectRefs(schema.Items, into);
        CollectRefs(schema.AdditionalProperties, into);
        CollectRefs(schema.Not, into);
        if (schema.AllOf is not null)
            foreach (var s in schema.AllOf) CollectRefs(s, into);
        if (schema.AnyOf is not null)
            foreach (var s in schema.AnyOf) CollectRefs(s, into);
        if (schema.OneOf is not null)
            foreach (var s in schema.OneOf) CollectRefs(s, into);
        if (schema.Properties is not null)
            foreach (var p in schema.Properties.Values) CollectRefs(p, into);
    }

    /// <summary>Resolve a spec property name back to the CLR property, using the SAME name
    /// derivation the generator used: an explicit [JsonPropertyName] wins (none exist in Contracts/
    /// by convention — defensive), else camelCase — the naming of the JSON options Swashbuckle
    /// generates from (see the OpenAPI block in Program.cs).</summary>
    private static PropertyInfo? ResolveClrProperty(Type clrType, string specPropertyName)
    {
        foreach (var property in clrType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var wireName = property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name
                ?? JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            if (string.Equals(wireName, specPropertyName, StringComparison.Ordinal))
                return property;
        }
        return null;
    }

    /// <summary>TRUE for [JsonIgnore(WhenWritingNull)] / [JsonIgnore(WhenWritingDefault)] — the
    /// member can be ABSENT from the wire, so it must not be claimed required. (Condition=Always
    /// members never reach here — Swashbuckle excludes them from the schema entirely;
    /// Condition=Never members are always serialized → required.)</summary>
    private static bool IsConditionallyIgnored(PropertyInfo member) =>
        member.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition
            is JsonIgnoreCondition.WhenWritingNull or JsonIgnoreCondition.WhenWritingDefault;

    /// <summary>TRUE for a CLR-NULLABLE member (a <c>Nullable&lt;T&gt;</c> or a nullable reference
    /// type). The caller applies it only to a member whose spec schema is a bare $ref (a nullable
    /// complex type, e.g. RosterEmployeeRow.OutgoingVikar) — S117: such a member is replaced by
    /// <see cref="WrapAsNullableComplex"/> with the OAS-3.0.3-legal nullable-complex wrapper AND
    /// claimed required (a bare $ref cannot carry nullable: true; required-without-nullable would be
    /// a never-null over-claim — see the class doc's nullable-complex wrapper paragraph).</summary>
    private static bool IsNullableMember(PropertyInfo member, NullabilityInfoContext nullability) =>
        Nullable.GetUnderlyingType(member.PropertyType) is not null
            || nullability.Create(member).WriteState == NullabilityState.Nullable;

    /// <summary>TRUE when the schema's type is <c>array</c>, with or without the null flag (a
    /// nullable array is still an array).</summary>
    private static bool IsArray(OpenApiSchema schema) =>
        schema.Type is { } type && (type & ~JsonSchemaType.Null) == JsonSchemaType.Array;

    /// <summary>S120 — apply the CLR ELEMENT nullability of a collection member onto an inline array
    /// schema's <c>items</c> (the nullable-ITEMS sibling — see the class doc): a CLR-nullable SCALAR
    /// element gets <c>items.nullable: true</c>; a CLR-nullable COMPLEX ($ref) element gets the S117
    /// <see cref="WrapAsNullableComplex"/> wrapper (defensive generality — zero such members exist in
    /// today's closure). Nested arrays are DESCENDED through the Items chain, each level carrying its
    /// own element's nullability. FAIL-CONSERVATIVE: an unresolvable element type (no array element
    /// info and not a single-generic-argument collection) leaves the items schema untouched.</summary>
    private static void ApplyElementNullability(OpenApiSchema arraySchema, NullabilityInfo collectionInfo)
    {
        var items = arraySchema.Items;
        if (items is null)
            return;
        var element = ElementNullability(collectionInfo);
        if (element is null)
            return; // fail-conservative: element type unresolvable → leave untouched

        var elementIsNullable = Nullable.GetUnderlyingType(element.Type) is not null
            || element.WriteState == NullabilityState.Nullable;

        if (items is OpenApiSchemaReference itemsReference)
        {
            // Complex ($ref) element. Its component schema is processed on its own closure pass —
            // only the NULLABILITY of the element position is decided here.
            if (elementIsNullable)
                arraySchema.Items = WrapAsNullableComplex(itemsReference);
            return;
        }

        if (items is not OpenApiSchema inlineItems)
            return; // fail-conservative: an items schema of no known shape → leave untouched

        if (elementIsNullable)
            MarkNullable(inlineItems);

        // Nested array element (e.g. IReadOnlyList<IReadOnlyList<decimal?>>) — descend with the
        // element's own nullability info so each Items level is decided by its own element.
        if (IsArray(inlineItems) && inlineItems.Items is not null)
            ApplyElementNullability(inlineItems, element);
    }

    /// <summary>The <see cref="NullabilityInfo"/> of a collection member's ELEMENT: array element
    /// info (<c>T[]</c>), or the single generic argument (IEnumerable&lt;T&gt;/IReadOnlyList&lt;T&gt;/
    /// List&lt;T&gt; etc.). Null for anything else (⇒ fail-conservative skip by the caller).</summary>
    private static NullabilityInfo? ElementNullability(NullabilityInfo collectionInfo)
    {
        if (collectionInfo.ElementType is not null)
            return collectionInfo.ElementType;
        var genericArguments = collectionInfo.GenericTypeArguments;
        return genericArguments.Length == 1 ? genericArguments[0] : null;
    }

    /// <summary>Set the null flag on a schema's type, which the OpenAPI 3.0 serializer writes as
    /// <c>nullable: true</c>. A schema with no type (any JSON value) gets the null flag alone: the
    /// serializer then writes <c>nullable: true</c> and still no <c>type</c>.</summary>
    private static void MarkNullable(OpenApiSchema schema) =>
        schema.Type = schema.Type is { } type ? type | JsonSchemaType.Null : JsonSchemaType.Null;

    /// <summary>S117 — the OAS-3.0.3-legal nullable-complex form that replaces a CLR-nullable
    /// complex member's bare $ref: <c>type: object</c> + <c>allOf: [$ref]</c> +
    /// <c>nullable: true</c>. (A reference serializes as ONLY its $ref, so the reference must sit
    /// inside the allOf of a new inline schema for the sibling keywords to be written.)</summary>
    private static OpenApiSchema WrapAsNullableComplex(OpenApiSchemaReference reference) => new()
    {
        Type = JsonSchemaType.Object | JsonSchemaType.Null,
        AllOf = new List<IOpenApiSchema> { reference },
    };
}
