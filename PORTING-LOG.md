# Porting log — `dca-archunit` (Java) → `DomainCentric.ArchRules` (.NET)

Append-only. One section per rule set; the core section is written by the coordinator.

## Core

- `DcaLayout` mirrors the Java class; patterns are regular expressions (ArchUnitNET has no `..` syntax). Defaults are PascalCase namespace segments (`Domain`, `Application`, `Adapter.Incoming`, …), controller suffix `Controller` (ASP.NET), use-case suffix `UseCase`.
- `IDcaRule.Selects` / `IDcaRule.Checks` mirror Java's `selects()` / `checks()`; `DcaRule.Of`/`Check` return `DcaRule.Undescribed`, completed with `.Selecting(...).Checking(...)` (both mandatory). Texts follow the Java wording sentence by sentence and deviate only where the .NET reading differs (namespaces, `I`-prefixed markers, attributes, async ports - `PublishAndClearEventsAsync`); the rule catalog tool writes them as `selects`/`checks`, the knowledge catalog shows a **.NET reading** block wherever the texts differ.
- `FrameworkAnnotations` (roles holding annotation names; presets `spring`/`jakarta`/`quarkus`/`micronaut`/`none`) → `FrameworkTypes` (roles holding type names: `ControllerBase`, `ApiControllerAttribute`, `PageModelBase`, `TransactionScope`; presets `AspNetCore()` and `None()`, adjusted with a `with` expression). .NET has no injectable stereotype, no listener attribute and no module declaration; the affected rules are n/a and listed per set.
- `package-info` annotations → attributes on a **marker class residing directly in the context root namespace** (`[BoundedContext("Cart")] public static class CartContext {}`); read by reflection (`DcaArchitecture.NamespaceAttribute(s)<T>`). Repeatable annotations → `AllowMultiple = true`, no container attributes.
- `DcaRule.of` → `DcaRule.Of` evaluates the ArchUnitNET rule; failed `EvaluationResult`s become violation lines; an empty selection passes (ArchUnitNET would fail it — "requires positive evaluation").
- Assertion type: `DcaRuleViolationException` (no test-framework dependency); xUnit integration lives in the separate package `DomainCentric.ArchRules.Xunit` (the Java `junit` sub-package is `compileOnly`; NuGet has no equivalent that keeps NUnit/MSTest users clean).
- New rule set `DotnetRules` (`DCA-NET-001…`) for rules that only make sense in .NET (domain stays synchronous, `Async` suffix on Task-returning port methods, use cases expose exactly one `ExecuteAsync`).
- **Release blind spot** (found by the hexagonal port, verified with a probe): ArchUnitNET 0.13.4 drops struct-based async state machines, which the compiler emits in optimized builds; dependencies used only inside `async` bodies then vanish from `Dependencies`. Debug builds emit class state machines whose dependencies ArchUnitNET merges into the declaring type. Decision: `DcaArchitecture.Load` refuses JIT-optimized assemblies (`InvalidOperationException` naming the assembly) unless `allowOptimizedAssemblies: true`; README, CI and the sample run architecture tests in Debug. Worth an upstream issue at TNG/ArchUnitNET.
- **Markers always loaded**: `DcaArchitecture.Load` also loads the `DomainCentric.BuildingBlocks` assembly into the ArchUnitNET model. ArchUnitNET resolves `typeof(IDomainService)` against the loaded architecture and throws `TypeDoesNotExistInArchitecture` when nothing references the marker — found when the minimal consumer (no domain service, no factory, no open host service) failed DCA-ADV-009/010/013/014 and DCA-STR-005. Rules select by root-namespace regexes, so the extra types do not enter their selections (verified: 237 self-tests unchanged, sample 110/110).
- `PORTING.md` corrections after the port: `Types().That()` has no `AreNotInterfaces()` in 0.13.4 (use `FollowCustomPredicate`); `SharedKernelAttribute` lives in `.Ddd.Strategic.Relationships` and must be fully qualified inside a `…SharedKernel` namespace.
- Non-generic base interfaces `IEntity`, `IAggregateRoot`, `IRepository` added to the building blocks so assignability can be tested without closing generics.

## Hexagonal, Layered, Onion

Ported by one agent; the three sets share **one fixture tree** `tests/DomainCentric.ArchRules.Tests/Fixtures/Hexagonal/{Good,Bad}` (contexts `Ordering`, `Shipping`, shared kernel, `Infrastructure.Config`). Test classes: `Rules/HexagonalRulesTests.cs`, `LayeredRulesTests.cs`, `OnionRulesTests.cs`. Framework shims live in `tests/…/Shims/AspNetCore.cs` (`Microsoft.AspNetCore.Mvc.ControllerBase`, `ApiControllerAttribute`, `Microsoft.AspNetCore.Mvc.RazorPages.PageModel`, plus `Microsoft.EntityFrameworkCore.KeylessAttribute` as ORM-attribute stand-in). `System.Transactions.TransactionScope` is the real BCL type.

- **Ported:** DCA-HEX-001…010, DCA-LAY-001…005, DCA-ONI-001…003. **n/a:** none.
- **Semantic deviations**
  - DCA-HEX-003: "controller" = name ends with `Controller` or `layout.RestControllerSuffix`, **or** derives from `FrameworkTypes.ControllerBase`/`PageModelBase`, **or** carries `ApiControllerAttribute` (Java: name only). Repository dependency = target assignable to non-generic `IRepository`.
  - DCA-HEX-006/007: event-consumer exemption is the namespace `…Adapter.Incoming.Event` (Java `..adapter.incoming.event..`).
  - DCA-HEX-009: "top level" = `!IType.IsNested`; the `package-info` exclusion has no counterpart.
  - DCA-LAY-004: `@Transactional` on methods/classes → "type has a dependency on `FrameworkTypes.TransactionScope`"; allowed in application layer and outgoing adapters (as in Java).
  - DCA-LAY-005: the building-blocks types are not part of the analysed root namespace, so the rule inspects `typeof(IOutputPort).Assembly` by reflection (namespace `DomainCentric.BuildingBlocks.Hexagonal.Ports.Out`).
  - DCA-ONI-002: hand-written loop over `IType.Dependencies`; allowed = `layout.DomainPattern` (covers the shared kernel domain), `ThirdPartyNamespacesAllowedInDomain`, building-blocks `Ddd.Tactical` and `Hexagonal.Ports.Out`. Subjects are the application's domain types only (Java also selects the marker packages themselves).
  - DCA-ONI-003: "no Spring/JPA annotations" → no attribute on a domain-model type or its members whose namespace is outside `ThirdPartyNamespacesAllowedInDomain`. Caveat: `System.ComponentModel.DataAnnotations.Schema.[Table]` etc. are under `System` and therefore *allowed* by the default list; EF Core's own attributes (`Microsoft.EntityFrameworkCore.*`) are caught.
- **Without negative fixture:** DCA-LAY-001 (diagnostic, never fails), DCA-LAY-005 (checks the published building-blocks assembly, which only contains interfaces).
- **Core gap found (not fixed, affects every dependency rule):** ArchUnitNET drops the compiler-generated async state machine (`<Method>d__N`) and does not fold its dependencies into the declaring type — a dependency that appears **only inside an `async` method body is invisible** to `Types().Should().NotDependOnAnyTypesThat()` and to `IType.Dependencies`. Fixture violations therefore sit in fields or synchronous members. Candidate fix in `DcaArchitecture`/`ArchLoader` configuration or a core helper that merges nested compiler-generated types' dependencies.

## Strategic

- Ported: `DCA-STR-001` … `DCA-STR-010` (all ten, same order). N/a: none.
- `package-info` annotations → `[BoundedContext]`/`[SharedKernel]` on the context marker class (`arch.BoundedContexts`, `arch.SharedKernelNamespace`).
- ArchUnit `..api..` / `..events..` / `..acl..` / `..adapter.incoming.openhost..` / `..adapter.outgoing.event..` → regex "segment path anywhere on segment boundaries" with PascalCase segments `Api`, `Events`, `Acl`, `Adapter.Incoming.OpenHost`, `Adapter.Outgoing.Event` (adapter/incoming/outgoing segments from `DcaLayout`, `OpenHost`/`Event` literal like in Java).
- `noClasses().that()…dependOnClassesThat().resideInAnyPackage(p…)` → `Types().That()…Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(alternation)`. `Types()` (not `Classes()`) so interfaces and records are subjects too.
- `DCA-STR-005` uses `HaveAnyAttributes(typeof(OpenHostServiceAttribute))` — the attribute may sit on classes *and* interfaces (`AttributeTargets.Class | Interface`), unlike Java where only classes were annotated.
- `DCA-STR-008` "beRecords" → hand loop over `arch.Classes` implementing `IIntegrationEvent` with `Class.IsRecord`; `record struct`s are ArchUnitNET structs and pass implicitly.
- `DCA-STR-009` name suffixes via `HaveNameMatching("(EventTranslator|ACL|AntiCorruptionLayer)$")`.
- Diagnostics `DCA-STR-001` print to `Console`; `DCA-STR-010` stays a no-op.
- No negative fixture: `DCA-STR-001` (diagnostic), `DCA-STR-010` (documentation-only).

## ContextMap

- Ported: `DCA-MAP-001` … `DCA-MAP-005`, `DCA-MAP-007` … `DCA-MAP-013` (12 rules). N/a: `DCA-MAP-006` (Spring Modulith `allowedDependencies` agreement — .NET has no module system annotation; project boundaries take that role).
- `contractPackages` (ArchUnit `..` patterns) → `ContractNamespaces` (namespace *prefixes*, matched with `DcaLayout.IsBelow`).
- Channel package `api`/`events` → namespace segment `Api`/`Events` (`Consumes.ToString()`), so `<Ctx>.Api` / `<Ctx>.Events` are the published interfaces.
- Dependency-based rules (`007`–`011`) are hand loops over `arch.Types` and `IType.Dependencies` (target namespace below the channel/contract namespace, self-references ignored) instead of fluent `noClasses().that().resideInAPackage(..).and().resideOutsideOfPackage(..)`; one violation line per offending type. Semantics identical; messages name the offending type.
- Enum/attribute wording in messages follows .NET (`Implemented`/`Planned`, `AntiCorruptionLayer`, `[Upstream("Catalog", Translation..., Consumes...)]`).
- Mermaid id normalization (`ext_` + lowercase, non-alnum runs → `_`) copied verbatim for `DCA-MAP-003`.
- Private helpers in the rule class (no core gap): `AllRootNamespaces` (via `arch.RuntimeTypes()` + `RootContextNamespace`), `TypesBelow`, `DependsOnNamespace`.
- No negative fixture: `DCA-MAP-013` (diagnostic).

## Dotnet

.NET-native set (`DCA-NET-001…005`, `Name = "dotnet"`), no Java counterpart; `NotApplicable` is empty. Decided design: ports are async-only, the domain stays synchronous.

- `DCA-NET-001` Domain layer must stay synchronous — every type in `AllDomainPatternsWithSharedKernel()` must have no ArchUnitNET dependency on `System.Threading.Tasks.Task`/`Task<T>`/`ValueTask`/`ValueTask<T>` or `System.Threading.CancellationToken` (checked on `IType.Dependencies` target names, so return types, parameters, fields and async bodies are all covered — in Debug builds).
- `DCA-NET-002` Port methods returning Task must end with Async — reflection over every interface below the root assignable to `IInputPort` or `IOutputPort`; declared public instance methods (accessors excluded): awaitable return ⇔ `Async` suffix, in both directions.
- `DCA-NET-003` Use cases must expose exactly one ExecuteAsync — concrete classes implementing `IUseCase<,>`: exactly one public `ExecuteAsync`, returning `Task<T>`, last parameter `CancellationToken`.
- `DCA-NET-004` Value objects should be records or readonly record structs — `IValue` implementations in the domain (all contexts + shared kernel domain) are records (`Class.IsRecord == true`) or value types.
- `DCA-NET-005` Identifiers should be readonly record structs — `IId` implementations anywhere below the root are value types **and** records. Record detection for structs: ArchUnitNET has no record flag for `Struct`, so the compiler-generated `PrintMembers(StringBuilder)` method is used as the tell-tale (present on `record struct`, absent on plain structs). `readonly` itself is not enforced (no reliable flag; `IsReadOnlyAttribute` would be the next step).
- Fixtures `Fixtures/Dotnet/{Good,Bad}` (single file each, namespaces spell the folder path); every rule has a Good pass and a Bad fail — `NoNegativeFixture` is empty.

## ContextMapRenderer

Port of `contextmap/ContextMapRenderer` to `DomainCentric.ArchRules.ContextMap.ContextMapRenderer` — same fluent API in PascalCase (`Of`, `IncludeExternalSystems`, `IncludePlanned`, `WithMermaid`, `WithTitle`, `Render`, `WriteTo(string)`), same markdown structure: headings, table columns, row order (contexts sorted by short name, ordinal), mermaid node/edge syntax, labels (`ACL`/`Conformist`, `api`/`events`, `implemented`/`planned`, `outbound`/`inbound`, ` / planned` suffix), `ext_<slug>` ids, partnership dedup and `—` placeholders.

- Wording deviation, deliberate: the preamble names `[BoundedContext]`/`[Upstream]`/… "context attributes" and "`api`/`events` namespaces, `[OpenHostService]`" where the Java text says `@Upstream` "package annotations" and "named interfaces". Structure and every generated data line are identical.
- Published interfaces: Java requires classes in `<ctx>.api` **and** a Spring Modulith `@NamedInterface` (falls back to class presence without Modulith). .NET has no such declaration, so type presence in `<Ctx>.Api` / `<Ctx>.Events` (segment matched case-insensitively, rendered lowercase) stands alone. `[OpenHostService]` is not evaluated by the renderer (neither is it in Java).
- `WriteTo` writes UTF-8 without BOM and creates parent directories, like `Files.writeString`.
- Fixture `Fixtures/ContextMapRender` mirrors the Java fixture (Cart/Catalog/Shipping, planned upstream, external "Carrier API", symmetric partnership); tests mirror the five Java assertions (module short names are PascalCase here: `Cart`, `Catalog`, `Shipping`).

## UseCase

- Ported: `DCA-USE-001` … `DCA-USE-011` (all 11). N/a: `DCA-USE-013` (2026-08-30; "no remote-capable port inside a @Transactional use case" — .NET marks no use case transactional, the boundary is a decorator or `ITransactionBoundary.InTransactionAsync`; `DCA-NET-006` covers the .NET side by keeping EF Core/System.Data/System.Transactions out of the application layer) and `DCA-USE-012` (2026-08-30; "publishing use cases must be transactional" guards Spring's after-commit relay, which has no .NET counterpart — after-save delivery is the outbox adapter's job).
- `DCA-USE-001`: matches interfaces named `InputPort` **or** `IInputPort`; they must reside exactly in `DomainCentric.BuildingBlocks.Hexagonal.Ports.In` (only types below the root namespace are loaded, so effectively: no application may define its own base input port).
- `DCA-USE-002/003/006/008` use `Types()` (records are classes, `record struct`s are structs — both are covered). `DCA-USE-006` exempts `IValue` implementors as in Java.
- `DCA-USE-004/005/007` ("final or records"): a `Command`/`Query`/`Result` **class** in the application layer must be a record or `sealed`; structs and interfaces are not checked (hand-written loop, `Class.IsRecord`/`IsSealed`).
- `DCA-USE-009`: "calls `save` on a `Repository`" → calls `SaveAsync` on a type assignable to `IRepository`; "calls `publishAndClearEvents` on a `DomainEventPublisher`" → `PublishAndClearEventsAsync` on `IDomainEventPublisher`. **Deviation in mechanics:** `await`ed calls are compiled into a nested async state-machine type that ArchUnitNET does not load (`MethodCallDependency`s of the use case class only show the `AsyncTaskMethodBuilder` plumbing). The rule therefore falls back to a reflection-based IL scan (`call`/`callvirt`/`newobj` targets of the runtime type and its nested types) when the model shows no call — private helper in `UseCaseRules`; a core-level "calls including nested state machines" helper would be the natural home if another rule needs it. The IL scan also keeps the rule working on Release builds, where the state machine is a struct. The Bad fixture's `CancelOrderUseCase` is `async`, so this fallback is what detects it (verified in the Debug test run).
- Rules without negative fixture: none (Bad fixture: own `IInputPort`, Command/Query/Result in the domain, mutable non-sealed Command/Query/Result, `CancelOrderResponse` in the application, `CancelOrderUseCase` saving without publishing and returning a DTO, `Order.ToDto()` in the domain).
- Fixture note: the context is named `Ordering` (not `Order`) because a namespace segment `Order` would shadow the aggregate type `Order` inside `…Order.Domain.Model`; the `[SharedKernel]` attribute is written fully qualified because the `SharedKernel` namespace segment shadows it.

## Naming

- Ported: `DCA-NAM-001`, `003`–`011` (10). N/a: `DCA-NAM-002` (`@Service` — .NET has no service stereotype; use cases are registered in the DI container by code).
- `DCA-NAM-001`: non-record classes in the application layer assignable to `IInputPort` (Java: `implement(UseCase)`; every `IUseCase<,>` is an `IInputPort`) must end with `UseCaseSuffix`. Assignability via the ArchUnitNET model with a reflection fallback (generic interface closure).
- `DCA-NAM-003`: input-port interfaces must be named `I*InputPort` — the .NET `I` prefix is an **additional** expectation; base names `InputPort`/`IInputPort`/`UseCase`/`IUseCase` are excluded as in Java. Id/title unchanged.
- `DCA-NAM-004`: interfaces containing `Repository` (except `Repository`/`IRepository`) must end with `Repository`; no `I` prefix demanded (Java parity).
- `DCA-NAM-005` (`@Controller`) → classes deriving from `FrameworkTypes.ControllerBase` **without** `[ApiController]`, or from `FrameworkTypes.PageModelBase`, must end with `Controller`. **Deviation:** Razor `PageModel`s are included (DCA names them `*PageController`; plain Razor Pages convention would be `*Model`). `DCA-NAM-006` (`@RestController`) → classes carrying `FrameworkTypes.ApiControllerAttribute` must end with `RestControllerSuffix` (layout default `Controller`, Java default `Resource`).
- `DCA-NAM-009`: technical bucket segments matched case-insensitively (`Entities`, `ValueObjects`, `Helpers`, `Util`, `Utils`) anywhere below the root namespace.
- `DCA-NAM-010`: additionally flags the `Implementation` suffix (`Manager|Helper|Util|Utils|Impl|Implementation`).
- `DCA-NAM-011`: `Root.*.Adapter.Incoming.Web` and below (segments from the layout, `Web` literal as in Java).
- Uses the shims `Microsoft.AspNetCore.Mvc.ControllerBase`, `ApiControllerAttribute`, `RazorPages.PageModel` from `tests/…/Shims/AspNetCore.cs` (created by the Hexagonal/Layered/Onion agent; not modified).
- Rules without negative fixture: none.

## Cycles

- Ported: `DCA-CYC-001` … `DCA-CYC-004` (all 4). N/a: none.
- Java `slices().matching(base + ".(*).domain.model..")` → `SliceRuleDefinition.Slices().Matching($"{Root}.(*).Domain.Model")` etc. — one slice per context for the given layer; ArchUnitNET's `Matching` includes sub-namespaces of the captured pattern (verified: the Bad fixture with `Alpha.Domain.Model ↔ Beta.Domain.Model`, `Alpha.Application.Shared ↔ Beta.Application.Shared`, `Alpha.Adapter.Incoming ↔ Beta.Adapter.Incoming`, `Alpha.Adapter.Outgoing ↔ Beta.Adapter.Outgoing` fails each rule; the Good fixture passes). Segment names come from `DcaLayout`; `Model` is literal as in Java.
- Rules without negative fixture: none.

## Tactical

- **Ported:** DCA-TAC-001 … DCA-TAC-022 (all 22, Java order, same ids/titles/rationales with .NET wording: `IAggregateRoot`, `IId`, `IValue`, `IRepository`, `IStore`, "namespace", "sealed"/"readonly", "property setter").
- **n/a:** none (`TacticalPatternRules.NotApplicable` is empty).
- **Semantic deviations / .NET readings:**
  - Assignability to the markers is decided by reflection on the runtime type (`arch.RuntimeType`), falling back to ArchUnitNET `IsAssignableTo(fullName)` for referenced-only types — ArchUnitNET does not reliably see interfaces implemented by a base class from another assembly (`AggregateRootBase<,>`).
  - "fields" (Java `getAllFields`) → instance **fields and properties**, inherited included (`Class.MembersIncludingInherited`); compiler-generated members (`<X>k__BackingField`, `EqualityContract`) are skipped. Collection element types come from the member's `GenericArguments` (any generic, not only `List/Set/Collection`).
  - DCA-TAC-004: an `IId`-typed field or property is required (Java semantics kept; `Id` by name alone is not enough). Because `IEntity<TSelf,TId>` forces `TId Id`, the negative fixture implements the non-generic `IEntity` with a `string Id`.
  - DCA-TAC-005: records and structs are exempt (Java: records); "package-private" → `internal`.
  - DCA-TAC-006/011: a setter is a property whose `Writability == Writable` (an `init` accessor is `InitOnly` and therefore not a setter) or a `Set*` method with one parameter returning `void`. 006 = public only; 011 = any visibility (Java `isSetter` had no visibility filter either).
  - DCA-TAC-009: `final class` → `sealed`; **records must be `sealed` too** (a C# record is inheritable, unlike a Java record); structs (incl. `record struct`) and abstract classes are exempt.
  - DCA-TAC-010: `readonly` fields and no `Writable` property; records/structs/enums exempt (a mutable `record struct` with `{ get; set; }` is thus not flagged — use `readonly record struct`).
  - DCA-TAC-012: record/struct/enum, else runtime type declares `Equals(object)` and `GetHashCode()` somewhere below `object`/`ValueType` (Java: `getAllMethods` minus `Object`).
  - DCA-TAC-013/016/018: the interface-name convention is `I<Aggregate>Repository` / `I<Name>Store`; the leading `I` is stripped before the aggregate name is resolved (016) and `IRepository`/`IStore` themselves are excluded like Java's `Repository`/`Store`.
  - DCA-TAC-016 keeps the Java **name-based** resolution (`I<X>Repository` → class `X` in the same context must be an `IAggregateRoot`; unresolvable → violation). The generic argument of `IRepository<TAggregate,TId>` cannot be misused because the interface constrains `TAggregate : IAggregateRoot<,>` at compile time.
  - DCA-TAC-017: return types are unwrapped recursively via `ReturnTypeInstance.GenericArguments` (`Task<Shipment?>`, `Task<IReadOnlyList<T>>`, …). Only declared (not inherited) methods, like Java `getMethods`.
  - DCA-TAC-021: forbidden names are `FindByIdAsync/SaveAsync/DeleteByIdAsync/DeleteAsync`, the non-`Async` forms and the Java camelCase names. ArchUnitNET `MethodMember.Name` carries the parameter list (`SaveAsync(System.String)`), so names are compared before the `(`.
  - DCA-TAC-022: "record" = `Class.IsRecord` or a struct; must implement `IValue`; types implementing `IFactory` are excluded as in Java.
  - Fluent-API-free: every rule is a `DcaRule.Check` loop over `arch.Types`, because the fluent `AreAssignableTo(typeof(...))` could not be trusted for markers implemented through a base class in another assembly (see first bullet). Namespaces are matched with the `DcaLayout` regexes.
- **Rules without negative fixture:** none — every rule has a Good pass and a Bad fail (`TacticalPatternRulesTests`: 45 tests, 1 shape + 22 good + 22 bad).
- **Note for the coordinator:** the shared build was red from other agents' files during this port (`AdvancedPatternRules.cs`, `UseCaseRules.cs`, `ContextMapRules.cs`); the tactical set was verified in an isolated copy with the other rule sets stubbed.

## Advanced

- **Ported (18/18):** `DCA-ADV-001` … `DCA-ADV-018`, same ids, order, titles and rationales (wording adapted: "package" → "namespace", `DomainEvent` → `IDomainEvent`, `@IntegrationEventType` → `[IntegrationEventType]`, "final" → "sealed"/"readonly", "Spring annotations" → "framework attributes").
- **n/a:** none. The four "must not have Spring annotations" rules (`004`, `011`, `015`, `018`) are ported with the .NET reading from `PORTING.md`: the type carries no attribute whose namespace is outside `DcaLayout.ThirdPartyNamespacesAllowedInDomain` / the building blocks / the domain layer itself (read via reflection `GetCustomAttributesData()`, so compiler-generated `System.Runtime.CompilerServices.*` attributes are allowed). Bad fixtures use stand-in stereotype attributes under `…Bad.Infrastructure.Stereotypes` (`[Component]`, `[Service]`).
- **Semantic deviations:**
  - `001` "be records": C# `record` (`Class.IsRecord`) **or** a struct (`record struct`s are `Struct`s in ArchUnitNET); `003` is only checked for non-record classes (must be `sealed`); enums are not classes in ArchUnitNET, so the Java `areNotEnums()` guard has no counterpart.
  - `006`/`007` "version field": any field on the type or its ancestors whose logical name is `version` (case-insensitive); an auto-property backing field `<Version>k__BackingField` counts as `Version`, so `record X(…, int Version)` is caught like the Java record component.
  - `008` "timestamp field": a field (incl. auto-property backing field) of type `DateTimeOffset` or `DateTime` (Java `Instant`/`LocalDateTime`/`ZonedDateTime`). A computed `OccurredOn => …` property has no field and violates — mirrors the Java fixture `OrderArchived`.
  - `012`/`016` "only final fields": every field on the type or its ancestors must be `readonly` (`FieldInfo.IsInitOnly`) or `const`; a settable auto-property therefore violates via its writable backing field, a get-only/init-only property passes. Field inspection uses reflection (`arch.RuntimeType`) instead of the ArchUnitNET member model.
  - `009` uses the pattern `^.*\.<DomainSegment>\.Service(\..*)?$` (Java `..domain.service..`).
  - `IIntegrationEvent` does not extend `IDomainEvent` in the building blocks (as in Java), so `002`/`008` do not apply to integration events and `007`'s "not an integration event" guard is only defensive.
  - ArchUnitNET 0.13.4 has no `AreNotInterfaces()` on `Types().That()` (contrary to `PORTING.md`); replaced by `FollowCustomPredicate(t => t is not Interface, …)`.
- **Rules without negative fixture:** none.
- **Gaps reported:** none in the core; no shims needed (no framework types involved).

## Cycles (follow-up, 2026-08-30)

- ArchUnitNET `SliceRuleDefinition.Slices().Matching("Root.(*).Domain.Model")` does **not** restrict the slice to the trailing segments: every type below `Root.<ctx>` is assigned to a slice named by its full sub-namespace, so `Product.Domain.Model` and `Product.Domain.Event` became two slices and their (legitimate) mutual references a "cycle" — reported identically by all four `DCA-CYC` rules. The dca-dotnet fixtures only had one namespace per layer and never noticed; `dca-ecommerce-sample-dotnet` did on its first run.
- Replaced by a hand-rolled check in `CycleRules.CheckSlices`: regex `^Root\.([^.]+)\.<Layer>(\..*)?$` assigns types to a slice per context, edges are `IType.Dependencies` between different slices, elementary cycles are enumerated (smallest node first, each once) and reported with their member dependencies. `DcaRule.Of` → `DcaRule.Check`. 237 self-tests unchanged, sample 111/111.

## .NET-only rules (follow-up, 2026-08-30)

- `DCA-NET-006` added: types in a context's `Application` namespace must not depend on `Microsoft.EntityFrameworkCore.*`, `System.Transactions.*`, `System.Data.*`, `Dapper.*`, `NHibernate.*`, `MongoDB.Driver.*`. The transaction boundary is a decorator around `IUseCase` or the `ITransactionBoundary` port; the adapter behind it is the only place that knows the framework. Fixtures: Good `ShipOrderUseCase` (`ITransactionBoundary.InTransactionAsync`, remote `ICarrierPort` outside), Bad `ShipOrderUseCase` (`TransactionScope` in the use case).
- `DCA-LAY-005` skips compiler-generated nested types in `Ports.Out` (found while `ITransactionBoundary` still lived there as `IUnitOfWork`: its default interface method produces a closure class and an async state machine). Same day it was renamed and moved to `Application.Transactions` — a transaction boundary is execution semantics, not an output port.

## Context discovery, module discovery, structural isolation (2026-09-03, planning WP-20 + WP-21)

- **Same one-segment bug as Java, same fix.** `DcaLayout.Segment` (`[^.]+`) in the wildcard patterns and
  the first-segment cut in `RootContextNamespace` meant a grouped (`Root.Sales.Order`), nested or flat
  layout matched no layer rule and passed for lack of subjects. `RootContextNamespace` now walks up to the
  nearest declared ancestor (memoised per namespace); `ContextName` is the namespace relative to the root
  (`Sales.Order`), used by `ContextMapRules`, `ContextMapRenderer` (the two `ShortName` copies are gone)
  and rule messages; `SimpleContextName` is `[Obsolete]`. All eight sample contexts sit at depth 1, so the
  identifier change is a no-op there — measured: `dotnet test` 127 + 29 + 113 green, `docs/context-map.md`
  byte-identical.
- **Module roots** (`ModuleRoots()`, shortest prefix owning a layer) drive every layer, hexagonal, onion,
  naming, tactical, use-case and .NET-only rule via `All*Patterns()`; declared contexts drive only the
  context-map rules and `DCA-STR-001/002`. ArchUnitNET's `ResideInNamespaceMatching` takes one regex, so
  the arrays are combined with `DcaLayout.AnyOf` (empty → `(?!)`, never an empty string that matches all).
  Rules whose helpers took only the layout (`AdvancedPatternRules.InDomain`, `IsAllowedAttribute`) take the
  architecture now, as `UseCaseRules.immutableApplicationModels` did in Java.
- **Cycle rules** slice by `ModuleRootOf(namespace)` instead of the one-segment capture group; the
  hand-rolled slicing stays (ArchUnitNET's `Slices().Matching` reports intra-context pairs as cycles).
- **Isolation is structural** (WP-21, same shape as Java): `DCA-STR-003/004/006` and `DCA-HEX-007` loop
  over `IsolatedModuleRoots()` on both sides; `DCA-STR-006`'s forbidden set is "foreign module minus its
  `Api`/`Events`", expressed as one regex with a negative lookahead (`(?!published)(?:foreign)`) because
  the fluent API has no "except". The four collect their per-module violations via `DcaRule.EvaluateAll`.
  `DCA-STR-005` accepts `Api` or any namespace under `Adapter.Incoming`. `Api`/`Events` come from
  `DcaLayout.ApiSegment`/`EventsSegment` everywhere; the renderer lower-cases them for the map labels so the
  generated document is unchanged. **No `DCA-LAY-006`** — deleted on the Java side before release.
- **allowEmptyShould asymmetry recorded:** .NET passes every empty selection (`DcaRule.Of`), so nothing
  had to change for transaction-script contexts; the `TransactionScript` fixture runs the whole catalog green.
- Fixtures `Fixtures/Layout/*` (grouped, flat, nested, grouped module, empty context, transaction script,
  grouped cycle, isolation) and tests `ContextDiscoveryTests`, `StructuralIsolationTests` — 300 self-tests.
  `ContextDiscoveryTests.NoRuleUsesTheWildcardPatterns` greps the rule sources so the wildcard cannot creep back.

## Features within a bounded context (2026-09-06, planning WP-23)

- `DCA-USE-014` and `DCA-CYC-005` ported the day Java added them, same ids/titles/rationales (namespace
  wording instead of package wording, as everywhere else). `USE-014` walks `ModuleRoots()`, takes the
  namespace relative to `<module>.Application`, skips `Application.Shared` and nested types (`IType.IsNested`
  — which also drops the compiler's async state machines) and collects all offenders into one
  `DcaRuleViolationException`. `CYC-005` reuses the hand-rolled slice graph of `CYC-001..004`: `CheckSlices`
  now takes a namespace→slice function; the layer rules pass "module root when below the layer", the new rule
  passes "`<module>.Application.<first child>`, null for `Shared`". Neither rule is `NotApplicable` — nothing
  here depends on a Java-only framework.
- Fixtures `Fixtures/Features/{CompatFixture,DepthFixtures,SliceFixtures}.cs` mirror the Java
  `fixtures.features.{compat,depth,slices}` packages one to one (`Application.Ordering.PlaceOrder`,
  `Application.Shared`, `Adapter.Incoming.Web.Ordering`); the `UseCase/Bad` and `Cycles/Bad` fixtures gained
  a mixed-depth use case and a `Quote ↔ Booking` cycle so the set-wide negative tests keep one failing case
  per rule. 319 self-tests. Rule count 112 → 114.

## Shaping the result (2026-09-06, planning WP-24)

- `DCA-USE-015` and `DCA-HEX-012` ported the day Java added them, same ids/titles/rationales (namespace
  wording). `USE-015` does not rely on the ArchUnitNET member model: ArchUnitNET exposes record positional
  properties, but not generic arguments of member types, so the rule resolves each `*Result` (non-`IValue`,
  application namespace) to its runtime `Type` via `DcaArchitecture.RuntimeType` and walks public properties
  and fields by reflection — `IsGenericType` → `GetGenericArguments()` (covers `IReadOnlyList<T>`,
  `IReadOnlyDictionary<K,V>` and `Nullable<T>` alike), records recognised by their synthesized `<Clone>$`
  method — record classes via `<Clone>$`, record structs via `PrintMembers` — parts being records anywhere in an
  application namespace (nested, next to the result, or in `Application.Shared`), arrays via their element type,
  generic parts through their type arguments and their own members, a visited set against
  self-referencing parts, `EqualityContract` skipped. Identity is `typeof(IAggregateRoot).IsAssignableFrom`
  / `typeof(IEntity).IsAssignableFrom`; each hit is reported with the member path. `HEX-012` mirrors
  `HEX-011`: incoming-adapter classes whose `Dependencies` target an `IDomainService`, plus the runtime
  type's constructor parameter types, since ArchUnitNET attributes async bodies to the state machine.
  Neither rule is `NotApplicable`.
- Fixtures: `UseCase/Good` gained `ListOrders` (a result of `IReadOnlyList<OrderSummary : IValue>`, a nested
  `OrderLine` part, a same-namespace `OrderTotals` part and a `Money?`), `UseCase/Bad` a `ListOrdersResult`
  with `IReadOnlyList<Order>`, a nested part holding `Order`, a sibling `LineView(OrderLine : IEntity)`, an
  `Application.Shared` part `OrderPart(OrderLine)`, an `Order[]`, a `record struct LinePart(Order)` and a generic
  `Boxed<int>(T Value, Order Extra)`;
  `Hexagonal/{Good,Bad}` gained `Domain/Service/PricingPolicy : IDomainService`, used by the Good use case,
  injected into the Bad `OrderController` and called statically by the Bad `OrderQuoteController`; the
  outgoing `InMemoryOrderRepository` keeps depending on domain types and stays green. 326 self-tests.
  Rule count 114 → 116.

## Review follow-up (2026-09-06)

The package review of `dca-java` (`notes/dca-java-review-2026-09-06.md` in the meta-repository) found ten
enforcement defects; four of them existed here too and are fixed the same day with the same semantics:
`DCA-MAP-001` inspects `NamespacesBelowRoot()` (nested marker classes included); `DCA-USE-015` walks public
instance members without `DeclaredOnly` and keeps the records on the current path instead of a global
visited set; `DCA-NAM-011` derives the web-adapter namespaces from `ModuleRoots()`; `.ignore` values are
one regular expression with indexed keys for several. Widened alongside Java: infrastructure means the
global namespace plus every isolated module's `Infrastructure` (`InfrastructureNamespaces()`,
`AllInfrastructurePatterns()`), used by `LAY-002/-003`, `HEX-004/-005`. Not needed here: the context-map
rules already collected every violation, normalised with the invariant culture and matched
`Equals(object)`/`GetHashCode()` exactly; `USE-012/-013` remain n/a. Fixtures: `ContextMap/Nested`,
`Layout/Infra`, view models in `Layout/{Grouped,Flat}`, `BaseListing`/`ArchivedOrdersResult` and a second
`LineView` in `UseCase/Bad`. Self-tests 326 → 336. Rule count unchanged (116).

## Recheck follow-up (2026-09-07)

The recheck of the Java follow-up (`notes/dca-java-recheck-2026-09-07.md` in the meta-repository) found that
`DCA-USE-009` here still checked class-wide while its rationale already promised per-method reasoning. Ported
the same day: `Rules/IntraClassCalls.cs` builds the directed call graph of a use case from the runtime type's
IL (the `IlCalls` scanner moved there from `UseCaseRules`); the compiler's async state machines
(`[AsyncStateMachine]` → every method of the nested type) and lambda closures (`ldftn`/`newobj` operands)
are units of the graph, joined to the method that declares them, and are reported under that method's name
(`ExecuteQuietlyAsync (via PersistAsync)`). `DCA-USE-009` judges every entry path to a saving unit, exactly
like the Java rule; `USE-012/-013` remain n/a. The second recheck the same day tightened the entry-point
definition on both sides: any non-private, non-compiler-generated unit is an entry point, called internally
or not (`Fixtures/Transactions/…/DirectEntry`, mirroring Java's `directentry`). Fixtures `Fixtures/Transactions` mirror
`fixtures.transactions` one to one (shared helper, split helpers, multi-step, shared save helper, recursion,
mutual recursion, save without publish). Parity of the other two recheck findings: `DCA-USE-015` already
resolved generic bases (reflection substitutes type arguments — `GenericResults.cs` fixtures added, green
before any change); `DCA-TAC-003` already rejected `IReadOnlyList<Category>` inside `Category`, but missed
`Category[]` and generic-base members — `DataMembers` now adds reflection-derived element types (arrays,
generic arguments, bound type parameters) next to the ArchUnitNET generic arguments. Self-tests 336 → 345.
Rule count unchanged (116).

## Structural parity (WP-26 Part A, 2026-09-08)

Writing the `Selecting`/`Checking` texts (WP-25) showed twelve rules still selecting via `layout.*Pattern`
(`Root.[^.]+.X`, direct children of the root only) although WP-20 had made discovery depth-independent:
`TAC-001/009/013/014/015/019/020/022`, `NAM-007/008/010`, `USE-008`. All now go through `arch.All*Patterns()`;
`ONI-003` and `TAC-001/009` dropped the extra `SharedKernel.Domain` scope (the shared kernel is a module root).
`STR-002` moved from per-context `Evaluate` (first failure wins) to `EvaluateAll`. Pinned by
`ContextDiscoveryTests.Undeclared.IsGovernedByTheTacticalAndNamingRulesAtDepthTwo` (a module two segments deep,
one offender per selection shape). The class remark in `DcaLayout.cs` - "The rules do not use them" - is true
again. Remaining Java↔.NET differences are semantic and listed in `planning/WP-26-dotnet-rule-parity.md` Part B.

## Semantic parity (WP-26 Part B, 2026-09-08)

Decided per row, .NET changed where the porting had drifted: `TAC-022` (interfaces selected), `ONI-002` (building
blocks: only `Ddd.Tactical` + `Ports.Out`), `NAM-001` (`IUseCase<,>` implementors only), `USE-015` (all
visibilities, no nested classes), `STR-007` (no interfaces), `STR-008` (`arch.Types` minus interfaces, so record
structs count). Kept as deliberate .NET readings, documented in the catalog: fields **and** properties in
`TAC-002..011`; `TAC-009` selects records and demands `sealed`; the attribute allow-list in `ONI-003`/`ADV-004/011/
015/018` (no stereotype attributes to name in .NET); `HEX-003` selects controllers by base class and
`[ApiController]` too; `STR-005` keeps `Types()` - the attribute allows interfaces and ArchUnit's `classes()`
includes interfaces as well, so this was never an asymmetry. Java moved for `ADV-012/016` (inherited fields) and
`NAM-010` (`Implementation`).


## Framework-neutral vocabulary (WP-30, 2026-09-09)

Twin of the Java change of the same day. `FrameworkTypes` gained `Name` (first positional component), `None()` and
`IsSet(role)`; `HexagonalRules.IsController`, `NamingRules.IsMvcController`/`IsApiController` and `DCA-LAY-004` treat an
empty role as "matches nothing". The roles were already role-named here (base classes and attributes, not stereotypes),
so no accessor was renamed. The four `NotApplicable` reasons (`DCA-NAM-002`, `DCA-USE-012/013`, `DCA-MAP-006`) and the
XML docs of `OnionRules`, `AdvancedPatternRules`, `LayeredRules`, `ContextMapRules`, `ContextMapRenderer` and
`FrameworkTypes` explain the Java rule in role terms instead of naming Spring. `FrameworkNeutralityTests` guards rule
texts, n/a reasons and the building-block XML docs (two sentences rewritten: `ITransactionBoundary`,
`IDomainEventPublisher`); `FrameworkTypesTests` pins the preset names and shows the catalog yields the same outcomes
under `None()` as under `AspNetCore()` on a fixture that leans on no framework type. No second .NET web-framework
preset: nothing in the ecosystem is worth one today. Self-tests 350 → 355.

## 2026-09-09 — WP-32 rule contracts

Immutable shape is shallow and includes inherited instance state and setter methods on
classes and records; .NET includes structs. USE-004/005/007, ADV-001 and STR-008 share
this predicate. TAC-003/007/008 include same-type and marker-interface references and
walk generic wrappers. HEX-003 uses configured controller roles or suffixes. .NET
TAC-010 includes record classes and structs, TAC-012 checks plain-struct equality,
NET-004 requires readonly struct values, NET-005 checks readonly identifiers, and
USE-015 selects struct results. No marker or rule id added. Generated texts follow
in the WP-37 batch; no release.

## 2026-09-09 — WP-33 conventions

NAM-010 allows Manager; USE-008 allows all adapters; TAC-014/019 allow application-local
ports; TAC-021 allows lookup by key. OperationContainers is copied immutably through
layout overrides and normalizes USE-014 marker-or-suffix selection. TAC-005 inspects
constructor callers, including record constructors: own-domain aggregate/entity/factory
or the entity itself allowed; application, adapter and foreign-context callers rejected.
Other aggregates in the same context remain the documented static-analysis limit.
Store marker documentation follows lifecycle semantics. No new marker or rule id.
TAC-022 retirement and generated catalogs follow in WP-37.

- 2026-09-09 WP-34 (unreleased): NAM-002 Java diagnostic never fails (.NET n/a); HEX-005 permits own/global infrastructure; ONI-003 and ADV-004/011/015/018 share exclusive role-by-target metadata checks. Java gains injectionSite/persistenceMapping presets and composed detection; .NET gains attribute namespaces and base-attribute detection, replacing the allow-list. No wiring guarantee; no new marker. Shared catalog regeneration pending WP-37.

- 2026-09-09 WP-35 (unreleased): shared new IDs USE-016 (operation invocation, including helpers) and USE-017 (effective public input-port surface); CYC-005 slices operations inside features, respecting containers; MAP-008 requires per-interaction translation evidence without package exclusivity. NET-003 uses the generic interface map (inherited/explicit valid). No coordination marker; anchored caller-side ignore is the explicit exception. Counts await the shared regeneration.

2026-09-09 WP-36: USE-012 ported with explicit-boundary and configurable transactional-attribute evidence; USE-013 stays n/a (runtime containment/remote calls need review). USE-009 conservative event-free exemption; STR-007 events-only, ADV-006/007 schema-name heuristic, HEX-006/007 wording synchronized. Minimal query/event-free/explicit consumers in both libraries, declarative consumer Java only.

## Catalog kinds and retired identities (2026-09-09)

Catalog entries distinguish enforced rules from informational diagnostics: LAY-001, STR-001, STR-010, MAP-013,
and Java NAM-002. Test runners and generated catalogs report both counts separately. Informational entries do
not prove architectural correctness or runtime wiring. `kind()` / `Kind` is explicit metadata, independent of severity.

Retired ids are never reused: MAP-003 delegates normalized-name collision handling to the context-map renderer;
ADV-003 is covered by ADV-001's immutable-shape check; TAC-022 is covered by TAC-008..012 for value models,
with enrichment guidance in the guide/catalog. `DcaRules.retired()` / `Retired()` retain reason, replacement and
version. Properties exclusions/severity settings and programmatic exclusions using these ids keep loading and
are reported as retired (`DcaRuleSelection.RetiredReferences`, one line per referenced id in the xUnit base with reason
and replacement); selecting a retired id (`OnlyIds`, `dca.rules.ids`) fails naming the replacement. Unknown ids still fail. The change is intentional in unreleased 0.4.0 for 0.3.0 consumers.

USE-001 retains consumer redeclaration coverage; LAY-005 checks imported consumer implementations in the reserved
building-blocks output-port namespace/package. An imported original interface passes. Name-discovery rules remain:
unmarked types would otherwise evade marker-only selection. Current counts come from generated `rules.json`,
including status and the separate retirement registry, rather than a hard-coded expected total.

## WP-39 parity update (2026-09-09)

Java building-blocks 0.2.0 makes event registration protected, matching the existing .NET visibility.
Factories delegate to aggregate creation. Both samples use Price, the six-field product-created v1 notification, ISO
money bounds/rounding, snapshot checkout and supplied-fact domain services. Role snapshots and invalid default quantities
are guarded. The independent shared specification has 45 vectors; final gate results are recorded in WP-39.
The first specification commit/SHA pin remains pending under the explicit no-commit instruction. No release was made.

2026-09-10 USE-012 widened in both libraries: the transaction-boundary requirement anchors on `Repository.save`/`deleteById`
(.NET `SaveAsync`/`DeleteByIdAsync`) as well as on the domain-event publisher. Reason: WP-36 made events optional, so an
event-free saving use case had no rule demanding a unit of work although a repository may write one aggregate as several
statements. Same path analysis, same messages (`saves an aggregate` / `deletes an aggregate` / `publishes domain events`).
Fixtures: Java `transactions/savenoboundary`, `eventpolicy/free/BoundedSaveUseCase`; .NET `EventPolicy.Free.BoundedSaveUseCase`,
`Free.DeleteUseCase`. Both samples pass unchanged (all 21 saving use cases per sample already draw the boundary).

2026-09-10 the review branch is merged into `main` in both libraries and the release entries are written:
`dca-building-blocks` 0.2.0 + `dca-archunit` 0.4.0, `DomainCentric.BuildingBlocks` 0.1.1 + `DomainCentric.ArchRules`
(+`.Xunit`) 0.4.0. Nothing is pushed, tagged or published; the markers must be released before the rules that depend on
their exact version. `dca-spring` and `dca-archunit-spring-modulith` stay at 0.2.0-SNAPSHOT and follow afterwards.

## 2026-09-21 — the third empty-selection guard: DCA-STR-012

`DCA-STR-012` is added to the strategic set in both libraries with the same id, title and texts: at least one
module owns a DCA layer. Found by the pre-publication review (F72). A code base whose layers are named
`core/` and `usecases/` instead of the configured segments yields no module root, so `allApplicationPatterns()`
is empty and the whole use-case set, the structural rules among them, match nothing and pass. The full catalog
reported exactly one violation on such a tree, and its message was `does not reside in any package []`.

This is the same defect class as an empty import (the loaders refuse it) and an undeclared bounded context
(`DCA-STR-011`), and it is the most likely first run of a brownfield code base that has not configured the
layout. The violation names the configured segments, the namespaces it did see, and the three ways out:
configure the segments, check the root namespace and the assemblies passed to `Load`, or switch the rule off
with a recorded reason. Negative fixture: Java `fixtures/nomoduleroot`, .NET `Fixtures/NoModuleRoot` — a
declared context whose layers carry names the layout does not know. Both are read by a separate test; the
shared bad fixtures own layers and are therefore excluded from the rule's negative sweep.

Inventory after this change: Java 121 ids (115 enforced, 6 informational, 3 retired), .NET 127 ids
(119 enforced, 5 informational, 3 retired, 3 n/a).

## 2026-09-20 — empty selections stop being green (TODO #28/#54)

`DCA-STR-011` is added to the strategic set in both libraries with the same id, title and texts: at least one package
(namespace) declares a bounded context. Without a declaration the context-map and isolation rules select nothing and
report success over an empty model. Negative fixture: Java `fixtures/strategic/undeclared`, .NET
`Fixtures/Strategic/Undeclared` — a module that owns a domain layer and declares no context. Both fixtures are read by a
separate test; the shared bad fixture declares its contexts and is therefore excluded from the rule's negative sweep.

The loaders now refuse a run that imported nothing. Java `DcaArchitecture.load` throws when no class was imported below
the base package; .NET `DcaArchitecture.Load` throws when the passed assemblies hold no type below the root namespace
(reflection over the assemblies, not over the built model — the always-loaded building blocks would otherwise make the
model look populated). `DcaArchitecture.of` / `Of` stay unchecked: an explicitly imported set is the caller's.

The import defect itself is Java-only: `load` dropped `DO_NOT_INCLUDE_JARS` / `DO_NOT_INCLUDE_ARCHIVES`, which also
excluded the sibling modules of a multi-module build, since `importPackages` already restricts the result to the base
package. `load(layout, ImportOption...)` narrows it again where a third-party artifact ships the project's own base
package. .NET names its assemblies, so it has no counterpart.

`DcaRules.only` / `Only` reject an unknown rule-set name and `allExcept` / `AllExcept` an identifier that is neither in
the catalog nor retired (TODO #54); `DcaRuleSelection` validated both all along.

## Errors

Twin of `dca-java`'s `ErrorHandlingRules` (`DCA-ERR-001` … `DCA-ERR-006`, `Name` = `"errors"`), pinned to the two
new building blocks `DomainException` (`Ddd.Tactical`) and `UseCaseException` (`Application`). Same ids, same
titles, same rationales; the mechanics texts speak namespaces instead of packages. Nothing is `NotApplicable`.

- **`UseCaseException`, not `ApplicationException`.** `System.ApplicationException` exists and Microsoft
  discourages deriving from it; a namespace-resolved clash would force a qualification in every file that has the
  implicit `System` using. Java follows the .NET name so both libraries say one word. The Java ADR-002 carries
  the decision.
- **ERR-004 classifies through the layout's attribute roles**, not a fixed list: container, persistence and
  transaction namespaces plus the explicit persistence attribute type names, direct or through a base attribute
  type — the same classification `DomainMetadata` uses. Type level only.
- **ERR-006 is informational in both libraries.** ArchUnitNET's type model contains no `throw` and no `catch`
  either; the diagnostic lists incoming adapters that drive an input port and depend on neither failure type.
- **ERR-006 counts a switch over a closed result (WP-171, 2026-11-07).** C# has no sealed hierarchy the compiler
  checks for exhaustiveness yet, so a closed result is a type deriving from a configured generic union base,
  `FrameworkTypes.ClosedResultBaseTypes`, matched by name (default `OneOf.OneOfBase`, no package dependency); its
  cases are the base's generic arguments. ArchUnitNET's type model already holds what a switch compiles to — a
  type test (`TypeCheckDependency`) and a case in a `Func<Case, …>` handler (`GenericArgumentMemberDependency`) —
  so no IL is read. Approximation: a member call on the union base names its cases as generic arguments as well,
  so any such call counts. A C# 15 `union` is not recognised yet; its compiled shape is to be checked at release
  and added as a further base name or as a separate detection. The Java twin reads sealed types and their
  permitted subclasses.
- **ERR-008 — closed results without a refusal case (WP-171, 2026-11-07), experimental, informational.** Same
  id as `dca-archunit` and `dca-rust`. Selects the closed results ERR-006 knows (a type deriving from a configured
  closed-result base, `FrameworkTypes.ClosedResultBaseTypes`), under `<Module>.Application`; lists each one none
  of whose base's generic arguments is assignable to the new `Refusal` role of `DcaMarkers` (default
  `Application.IRefusal`). Java reads a sealed type's permitted subclasses, recursively; here the cases are flat
  generic arguments. First written as an enforced rule demanding a refusal case; turned into a diagnostic the same
  day (decision "A"): a closed result may hold only successes (`Found | NoResult`, `Sent | AlreadySent`), and
  whether a case refuses is not visible in the type.
- **Port failures (WP-171, decision 8, 2026-11-07).** `PortException` → `InputPortException` → `UseCaseException`,
  and `PortException` → `OutputPortException`, abstract, in `Application` — the Java names; no platform type
  clashes. ERR-002 places every `PortException` subtype in the application layer, ERR-003 accepts `UseCaseException`
  or `OutputPortException`, ERR-004/005/007 and TAC-025 select through the port-exception role. ERR-006 lists an
  incoming-adapter type that catches an abstract port-failure base: Java reads the class file's constant pool,
  here the catch types come from `MethodBody.ExceptionHandlingClauses` of the runtime type and its nested types.
- **ERR-009 — a domain exception is constructed only in the domain layer (WP-186, 2026-11-07), experimental,
  enforced.** Same id as `dca-archunit` and `dca-rust`. ArchUnitNET's model does not load the compiler's state
  machines and closures, so the rule reads the IL through `IntraClassCalls` (as `DCA-TAC-005` does): every unit of a
  top-level type outside the domain layer and of its nested types, each `newobj` whose constructor's type is
  assignable to the `DomainException` role. A base-constructor chain is a `call`, not a `newobj`, so it is excluded
  by the instruction itself; Java excludes it by origin. IL carries no line numbers, so a finding names the type and
  the source-level method instead of a line.
- **ERR-010 — a port call is never wrapped in a catch of every failure (WP-143, 2026-11-20), experimental,
  enforced.** Same id as `dca-archunit`. Reads `MethodBody.ExceptionHandlingClauses` of every unit `IntraClassCalls`
  yields (state machines and closures included) for a top-level type in the incoming adapters or the application
  layer, and the IL with offsets (`IlInstructionsAt`): a typed clause whose try range calls a method of an interface
  assignable to the input-port or output-port role fails when it catches `Exception`, `SystemException`, `object`
  (a catch without a type), or the port-exception / input-port-exception role itself. Passed: the compiler's own
  state-machine clause (its handler calls `SetException`), a clause that rethrows (`rethrow`, or with an await in the
  clause `ExceptionDispatchInfo.Throw` after a handler that calls nothing), and filtered clauses. Java cannot see a
  rethrow and reports it.
- **The base types are excluded by namespace** (`DomainCentric.BuildingBlocks`): they are library code, and
  ERR-002 would otherwise report them as residing outside the project's layers.

## Configurable marker roles (TODO #50)

`DcaMarkers` in both libraries: the eighteen building-block types the rules select on, each named by its fully
qualified name and resolved through the layout (`DcaLayout.withMarkers` / `WithMarkers`, default
`DcaMarkers.dca()` / `DcaMarkers.Dca()`). Same role names in both, same default vocabulary per language
(`I`-prefixed here).

- **Java is a record with `with*` methods, .NET a record with `init` properties** used through a `with`
  expression — each language's idiom for the same thing, as with `FrameworkAnnotations` / `FrameworkTypes`.
- **A role names one type and must not be blank.** An empty role would select nothing and report success, which
  is the defect `DCA-STR-011` exists against; both libraries refuse it (Java in the constructor, .NET in
  `Roles()`, which the layout calls when it is built).
- **The strategic annotations are deliberately not roles.** The context-map and isolation rules read their
  members — the context a relationship names, the dependencies a module allows — and a type name carries no
  members. Stated in both libraries' documentation.
- **Two reflective spots resolve by name instead of by `Class`/`Type`.** The event-free proof walks a
  repository's generic binding, and the use-case surface rule walks an input port's declared methods; both
  compared a `typeof` before. Java compares the erased name, .NET the generic definition's name with and
  without the arity suffix (`IRepository` vs. `IRepository\`2`).
- **ArchUnitNET has no string overload** for `AreAssignableTo` / `ImplementInterface` / `BeAssignableTo` in
  0.13.4, so nine fluent selections became `FollowCustomPredicate` / `FollowCustomCondition` over
  `IType.IsAssignableTo(string)`. Behaviour is unchanged; `DoNotImplementInterface` became "not assignable
  to", which also excludes a type that inherits the marker through a base class.
- **`DCA-USE-015` (both) and `DCA-TAC-004` (Java) print the configured role's simple name** instead of the
  literal marker name. Unchanged output under the default roles.
- **Selection is by assignability in both**, never "implements this interface". Java's first cut kept ArchUnit's
  `implement(...)` in sixteen places, which matches an implemented interface only; a vocabulary whose marker is
  an abstract base class — jMolecules allows it — selected nothing and reported success. The `selects` texts had
  said "assignable to" all along, so the code now matches them.
- **The vocabulary's own code is excluded by derivation, not by a fixed package.** `declaringPackagePatterns()`
  / `DeclaringNamespaces()` yield the packages the role types live in; with the default roles that is the
  building blocks, with a project's own markers their own packages. Without this, `DCA-ERR-002` reported a
  project's own exception base class as "a domain exception outside the domain layer", and `USE-009`'s
  event-free proof would have walked into the vocabulary's own types.
- **`integrationEventPublisher` has a reader in Java only.** `DCA-USE-013` separates the output ports inside the
  transaction from those that may leave the process; it is `NotApplicable` in .NET, so the role sits there
  without a caller — deliberately, so that one configuration surface covers both languages.
- **The vocabulary in the report:** Java prints it as a passing diagnostic case of `DcaArchitectureTest`
  (`building block markers: dca (library default)`); .NET has no diagnostic case in its xUnit base class, so the
  line lives in `DcaLayout.MarkersReport()` and `ToString()`. Asymmetry of the test drivers, not of the rules.

## Transport-status role (`DCA-ERR-004`)

Both libraries gained the role that names the annotation fixing a type's protocol answer: `transportStatus`
in `FrameworkAnnotations`, `TransportStatusAttributeTypes` in `FrameworkTypes`. `DCA-ERR-004` forbids it on
the exceptions of the domain and application layers.

- **Java's presets fill it, .NET's do not.** Spring has `@ResponseStatus` and Micronaut `@Status`; Jakarta and
  Quarkus answer through an exception mapper, and ASP.NET Core through an exception handler, so those roles are
  empty and the rule selects nothing for them. The configuration surface is the same in both libraries either
  way, which is the point: a project with its own status attribute configures one role, not two mechanisms.
- **Type level only**, like the rest of ERR-004; a status annotation on a mapper method is the adapter's
  business and is not selected.


## 2026-10-10 — DCA-HEX-013, DCA-TAC-023, DCA-STR-013

Three rules join both libraries with the same ids, titles and rationales:

- **`DCA-HEX-013` — Outgoing Adapters must not depend on input ports** (hexagonal). Classes in
  `<module>.Adapter.Outgoing` of every module root; no dependency on a type assignable to the `InputPort` role.
  Java uses a fluent `noClasses()` rule, .NET a loop in the shape of `DCA-HEX-012`: dependencies from
  ArchUnitNET plus the runtime constructor parameters, because ArchUnitNET attributes an async member's body to
  its state machine. The `checks` text says so; otherwise it is Java's wording. Negative fixture:
  `Hexagonal/Bad/Ordering/Adapter/Outgoing/ReorderingAdapter.cs`.
- **`DCA-TAC-023` — Aggregate Roots must not declare public constructors** (tactical). Concrete, non-record
  classes assignable to the `AggregateRoot` role; no instance constructor the class declares itself is public
  (reflection, `DeclaredOnly`). Three .NET readings, each named in the texts: records are excluded for parity,
  with the C# reason — a positional record's primary constructor is public by the language; structs are excluded
  because a struct's parameterless constructor is always public; static constructors are not constructors in
  this sense. `internal`, `protected`, `private protected` and `protected internal` count as non-public, the
  reading of Java's package-private and protected. The compiler-generated record copy constructor never comes up
  because records are not selected. The good fixture's `Order` and `Category` got a private constructor and a
  static `Create` / `Reconstitute`; the bad fixture's `Order` keeps its public constructor. The fix hint names
  `Create(...)` / `Reconstitute(...)` in PascalCase.
- **`DCA-STR-013` — Interfaces in a module's events namespace must extend IIntegrationEvent** (strategic).
  Top-level interfaces in `<module>.Events` and below of every module root, the shared kernel's included;
  each must be assignable to the `IntegrationEvent` role. Java's exclusions of `package-info` and annotation
  types have no C# counterpart (neither is an interface here) and are left out of the `selects` text; nested
  interfaces are excluded in both. Title and rationale say "namespace" where Java says "package". Fixtures:
  `Cart.Events.IProductAddedTrigger` (with a nested `ILine` that is not selected) in the good tree,
  `Cart.Events.IProductRemovalTrigger` without the marker in the bad tree.

All three select through `DcaMarkers` roles and the layout's segments. Inventory after this change: .NET 130 ids
(124 enforced, 5 informational, 1 n/a in the sets; 5 retired in `DcaRules`), Java 124 ids in its sets
(118 enforced, 6 informational).

## 2026-10-15 — WP-109 review notes on the experimental rules

The first probes of the experimental rules in both samples (WP-109) showed four places where the two
libraries saw different things. Same ids, titles and rationales stay; what changed, and what stays apart:

- **`DCA-ERR-007`** — both `checks` texts end in the same sentence: a string that holds a code is listed as
  well, the type does not tell it from display text, the remedy is a typed value. No naming signal is read.
  Two readings stay apart, each in its own text: Java lists every type that is neither id, value, number nor
  platform type; .NET lists only strings, aggregates and entities.
- **`DCA-HEX-014`** — the GET-mapping role takes an entry `<attribute>#<property>=<value>` in both libraries.
  `AspNetCore()` adds `AcceptVerbsAttribute#HttpMethods=GET` (read from the attribute instance), Java's Spring
  preset `RequestMapping#method=GET` (read from the annotation, meta-annotations included). A mapping that
  names no HTTP method answers every method, GET included, and is selected in both (decision of 2026-10-15):
  an entry without a value, `<type>#<attribute>=`, matches when the attribute holds none. The readings differ
  where the frameworks do. Java: the method must carry the annotation (`RequestMapping#method=`; Spring makes no
  method without a mapping a handler), and the same annotation on the class adds its values, as Spring combines
  them. .NET: `IActionHttpMethodProvider#HttpMethods=` — every public instance method of a controller (not a
  page model) is an action, so carrying no verb attribute counts; `NonActionAttributeTypes` (`[NonAction]`, no
  Java counterpart) takes one out; verb attributes sit on methods only, so no class is read. JAX-RS gets no such
  entry: a method with `@Path` and no HTTP-method annotation is a sub-resource locator.
- **`DCA-HEX-016`** — .NET sees the bare enum value in a concatenation or a formatting call, because the C#
  compiler keeps the enum type in the IL; Java's compiler hands the value over as an `Object`, so Java lists
  only an explicit `name()` / `toString()`. The gap is named in Java's `checks` text and pinned by a fixture;
  .NET is unchanged.
- **`DCA-MAP-014`** — .NET now skips what Java skips: an entry a `Planned` upstream announces, an entry naming
  no module of the scan; `module :: *` is the whole module, a module root is named by its last segment. Without
  a module-declaration attribute the rule selects nothing in both libraries. No fallback was added: the .NET
  counterpart of a module declaration is the project reference, which the compiler drops from the assembly when
  no code uses it — the stale edge the rule looks for is not in the compiled model — and a fallback over the
  `[Upstream]` declarations would repeat `DCA-MAP-007` within its own set.

## 2026-10-29 — WP-160/161: layers and roles as `DcaMarker`, command and query as roles

Ported from `dca-archunit` (branch `wp-160-dca-marker`, three slices), same ids, same behaviour. Where .NET reads
differently:

- **Layer declarations (decision a + b).** A namespace carries no attribute, so the `package-info` declaration
  becomes an assembly attribute *of the configured type* whose first constructor argument (a string) names a
  namespace: it holds for that namespace and every namespace below it, the nearest one wins (b). An attribute of the
  configured type on the assembly that names no namespace places every type of the assembly (a) — nMolecules'
  project-per-layer shape. Precedence: the type's own attribute, then (b), then (a), then the path — (b) before (a)
  because a named namespace is the narrower statement. For (a) the layer namespace is the longest namespace the
  assembly's types below the root share; it decides the module root and the sub-segments (`Model`, `Shared`) as an
  annotated package does in Java. Proven with test-only attributes; the library ships none.
- **Notices** say "attribute" where Java says "annotation"; (a) adds two notices Java has no counterpart for — a
  namespace of the assembly whose path names another layer, and a (b) namespace declaring another layer than its
  assembly. The report line reads `layers: namespace (library default)` (Java: `path (library default)`).
- **Placement of reflected types.** Rules that walk runtime `System.Type`s (the result walk of `DCA-USE-015`, the
  enums of `DCA-HEX-016`) ask `PlacementOf(Type)`, which answers from the imported type when there is one and reads
  the reflected attributes otherwise.
- **`DCA-LAY-004`** keeps the .NET selection: the wiring exemption is the root and the shared kernel's
  infrastructure namespaces, not every module's own (Java now adds `inInfrastructure()` there, which also admits a
  module's own infrastructure — not mirrored: the `checks` text of both libraries says a module-infrastructure
  namespace is reported, so the Java change reads as an unintended widening to settle on the Java side).
- **`DcaMarkers.Is(role, type)`** answers for an ArchUnitNET type and for a reflected `System.Type`, because the .NET
  rules read both models; each rule keeps the order it asked them in before (the reflected type first where it
  decided before). `OfAttribute` counts on the type, its base types and its interfaces; .NET has no
  meta-annotations, so an attribute *derived from* the named one stands in for Java's meta-annotation. `OfSuffix`
  compares the simple name without the generic arity. Role names are the .NET property names (`AggregateRoot`,
  `Command`, `Query`).
- **Role routing beyond Java's list:** `DCA-LAY-004` asks the `TransactionBoundary` role (it named the library's
  port by a constant before) and `DCA-STR-008` selects by the `IntegrationEvent` role (it compared the implemented
  interfaces' names before) — the same with the default vocabulary, the role's reading where a project points it
  elsewhere. `DCA-USE-019`'s text still says "whose input ends in Query" in both libraries although it reads the
  query role; Java left it, so did this port.
- **`DcaMarkers.Is` refuses a generic parameter:** ArchUnitNET answers assignability for a type parameter with yes,
  which made every generic shared-kernel type "use the transaction boundary" in `DCA-LAY-004` once that rule asked
  the role (found by the .NET shop; the library fixtures have no generic type depending on its own parameter there).
- **`DCA-HEX-019`** names the layer and how the type was placed: `(type|namespace|assembly|path <namespace>)` —
  Java's `class`/`package` read `type`/`namespace` here, plus `assembly` for decision (a).
- **`DCA-LAY-007`** says "types" where Java says "classes" (records, structs and interfaces are selected alike) and
  passes over compiler-generated types as Java passes over synthetic ones; the context marker class sits in the module
  root's own namespace and is not listed.
- **`DCA-TAC-025`** counts a type's instance fields by reflection, a record's backing fields included, as the
  wrapper test always has; the nested-type exemption walks `DeclaringType`.

## 2026-11-07 — DCA-TAC-025: a yes/no fact may be a bool field (WP-186)

- Same change as `dca-archunit`: a field typed `bool` or `bool?` passes, a parameter is still reported. A property
  has no Java twin: a `bool` property passes when nobody outside sets it - no setter, a non-public one, or an `init`
  setter (read from the `IsExternalInit` modifier on the setter's return parameter) - and a public setter is
  reported as a flag argument, because it takes the bool as a parameter. A public non-readonly `bool` field is
  reported for the same reason, as Java reports a public non-final one and Rust a `pub` struct field.

## 2026-11-07 — DCA-TAC-026: an owned aggregate is loaded through its owner (WP-121)

- Same rule as `dca-archunit`. The marker follows the .NET convention of a non-generic base for reflection:
  `IOwned` (the role's type) and `IOwned<TOwnerId> : IOwned where TOwnerId : IId`. The owner id type is read by
  reflection from the generic interface with one argument whose definition carries the role; the aggregate id from
  the repository's `IRepository<,>` second argument or the aggregate's `Id` property. Methods are read from the
  runtime type and its interfaces, so the inherited `FindByIdAsync` is seen and does not count (one id parameter
  only). Parameters compare by exact runtime type (a `CancellationToken` beside them is allowed); the return type is
  walked through generic arguments and arrays, so `Task<T?>` and `ValueTask<T?>` count. A repository found by name
  takes the name with or without the leading `I`.

## 2026-11-07 — DCA-HEX-020: a claims-only check is declared on the route (WP-121 decision 2)

- Same rule as `dca-archunit`, read from the IL through `IntraClassCalls` (as `DCA-HEX-016`): every `MethodBase`
  operand of a non-nested incoming-adapter type and its compiler-generated units whose name matches
  `^(is(user)?inrole|has(any)?(role|authority))$`, ignoring case - `ClaimsPrincipal.IsInRole` included. The
  preset role is `FrameworkTypes.AuthorizationAttributeTypes` (`AuthorizeAttribute` in `AspNetCore()`). The Java
  sample's first cut showed why the plain accessors stay out: issuing a token passes the roles on.

## 2026-11-08 — DCA-TAC-025: the reconstituting factory may take a bool (WP-194 item 5)

- Same change as `dca-archunit`: a static method whose `ReturnType` is the runtime type and whose name is in
  `DcaLayout.ReconstitutingFactories` (`Reconstitute`, `Restore`, `OrdinalIgnoreCase`) skips its `bool`/`bool?`
  parameters. Recognised by name: no reconstitution marker exists in the building blocks.

## 2026-11-08 — DCA-ADV-021: domain services are used by the application only (WP-189)

- Same rule as `dca-archunit`, read from the IL through `IntraClassCalls` (as `DCA-ERR-007`): every non-nested
  runtime type outside the application layer that carries no domain-service role, with its compiler-generated
  units, so an async method's state machine counts as its owner. A `MethodBase` operand (call, callvirt, newobj,
  ldftn) whose declaring type carries the role is reported; a `newobj` from a type in the infrastructure layer is
  the composition root's construction and passes. Deviation from Java: a field operand is not read, so a public
  field of a service read directly is not seen (Java reports a field access); a property is a method and is seen.

## 2026-11-09 — DCA-HEX-021, DCA-USE-021, DCA-USE-022, DCA-TAC-025 negation enums (WP-193)

- **DCA-HEX-021** — read from the IL through `IntraClassCalls` (as `DCA-ADV-021`) over every non-nested runtime type in
  the outgoing adapter layer. A method operand whose declaring type carries the aggregate-root role is classified by
  `StateChangeOf`: non-static and returning `void`/`Task`/`ValueTask`; a `set_` accessor without the `IsExternalInit`
  modifier (an `init` accessor runs only while the object is built and passes - .NET-only reading, Java has none); or
  a `stfld` in the target's own IL onto a field of its type or a base type. Methods declared by a type in the namespace of the
  aggregate-root role's own marker pass (as Java: package equality), so the building blocks' `AggregateRootBase.ClearDomainEvents()`,
  which the outgoing event publisher calls after publishing, is not reported. `IntraClassCalls.IlInstructions` now
  resolves `InlineField` operands to `FieldInfo`.
- **DCA-USE-021** — the use cases of `OperationPolicy.Operation` (as `DCA-USE-019`). Every instance field, declared
  or inherited, must be `IsInitOnly` or literal; an auto-property with a `set` accessor is reported through its
  backing field (`init` backing fields are `initonly` and pass). C# keeps a captured primary-constructor parameter in
  a mutable compiler-generated field `<name>P` that cannot be made readonly; it is reported only when the IL of a
  non-constructor unit stores into it. Static fields are not read (Java: instance fields only as well).
- **DCA-USE-022** — the closed `IUseCase<,>` (role `UseCase`) a type declares itself: implemented by it and not
  inherited from a base class or another interface, so the input-port interface is reported and the class behind it
  is not. The last generic argument, unwrapped from `Nullable<>`, against string, bool, the integral and floating
  primitives, decimal and char.
- **DCA-TAC-025** — a domain enum's public static fields: exactly two whose names, lower-cased and without
  underscores, form one of the pairs yes/no, true/false, on/off, present/absent, enabled/disabled, or X with
  notX/noX/nonX/unX.

## 2026-11-09 — DCA-ONI-004, DCA-LAY-008: shared twins of DCA-NET-001 and DCA-NET-006 (WP-53)

Two new rules, same ids and texts as in `dca-archunit`, experimental, enforced. Both are the loops of `DCA-NET-001`
and `DCA-NET-006` over `type.Dependencies`, with the literals replaced by the layout settings `AsynchronousTypes`
and `PersistenceApiPrefixes`, read from the architecture under test (`arch.Layout`). The defaults are exactly what
the two dotnet rules check, so a project switching from one id to the other sees the same findings.
`DCA-ONI-004` matches a full name equal to an entry, or starting with the entry plus `` ` `` (a generic form,
`Task`1`) or `+` (a nested type); `DCA-LAY-008` matches by prefix and exempts a target equal to, or nested in,
`FrameworkTypes.TransactionalAttribute` - the declarative boundary `DCA-LAY-004` accepts (decision of 2026-11-09,
"declarative allowed"; empty in the AspNetCore preset, so by default nothing is exempt). `DCA-NET-001` and `DCA-NET-006` stay released
until the twins are; then they retire with these ids as replacement.

`DCA-LAY-006` was assigned once during development (WP-18, Java) and dropped before release; the id is not reused,
the new layered rule is `DCA-LAY-008`. The shared hexagonal good fixture draws its boundary with
`TransactionScope` - programmatic, the positive case of `DCA-LAY-004` - which `DCA-LAY-008` reports by decision;
`DCA-LAY-008` therefore takes its positive fixture from `Fixtures/PersistenceApi`, and a test pins the overlap.
`Fixtures/PersistenceApi/.../Declarative` shows the attribute passing and the scope beside it reported. Both negative fixtures are their own
trees (`Fixtures/Asynchrony`, `Fixtures/PersistenceApi`).

## 2026-11-20 — DCA-TAC-027: the model receives a domain gateway only as a parameter

- Same rule as `dca-archunit`, same title, rationale and selection; the checks text names properties, getters and
  the compiler-generated types. New `DcaMarkers` role `DomainGateway` (after `Specification`, default
  `IDomainGateway`). Reads the runtime type by reflection: declared fields (backing fields skipped, their property
  reported) and properties, static included, and declared non-special methods, through `InvolvedRuntimeTypes`. Reads
  the IL of the type and its compiler-generated nested units through `IntraClassCalls`: a `ConstructorInfo` of a
  gateway type, a `MethodInfo` on a non-gateway type outside the type whose return type is a gateway (a getter
  included), a `FieldInfo` of another type whose type is a gateway. A closure's own fields - a captured gateway
  parameter - belong to the type and are not reads of another type. Fixtures `Gateways/Bad` and `Gateways/Good`
  (the good value calls the parameter from a closure).

## Baseline dial (WP-52, 2026-11-09)

`dca.rules.freeze` and `dca.rules.freeze.store` are read as in Java; a frozen rule runs as
`FreezingArchRule.Freeze(rule, new JsonViolationStore(<store>/FrozenRules.json))`. Two adaptations sit between the
rule and the store, in `DcaRuleExecution`: the stored rule is keyed by the rule id rather than by ArchUnitNET's
generated description (which changes with the implementation and would silently start a new baseline), and a
violation is identified by its report line rather than by the evaluated type (ArchUnitNET's default), so a new
violation on a type that already had one is new - Java's text store keys by line as well. A failed result that
only says the selection was empty is not recorded. The store is a directory in both languages; the default is
ArchUnitNET's `../../../ArchUnitNET/Storage`, which from `bin/<configuration>/<framework>` is the test project.

Survey of the `DcaRule.Check` rules: 45 matched an id Java builds with `DcaRule.of` and were converted; each
selects types (or, in the cycles set, slices) and finds violations per selected object, so it is one rule. The
hand-written checks became `SelectionArchRule.ForEach(description, select, violations)`, an `IArchRule` that
evaluates every selected object and yields one failed result per violation line - the lines are the ones the
check reported before, and the fixtures did not change. The cycles set reports each cycle on the slice it starts
from (the smallest name in it). The remaining `Check` rules stay unfreezable for the reason Java gives: they loop
over contexts, declared relationships or code paths and assert across them (the `contextmap` set, most of
`tactical`, the reflective `ADV` checks, `ERR-002/004/005/009`, `HEX-005/007/019/021`, `LAY-004`, `NAM-013`,
`ONI-003`, `STR-002…004/006/011…013`, `USE-014…018/022`), and the `DCA-NET` rules have no Java twin. Freezable in
both: 75 ids (`rules.json`, `"freezable"`); `FreezeParityTests` fails when the sets drift apart.

## 2026-11-22 — DCA-STR-011, DCA-STR-012: green on a project without production code

Both guards pass in both libraries, with the same texts, when the model holds no production code: Java no class
imported below the base package, .NET no type below the root namespace (`DcaArchitecture.Types`; the building blocks
the loader always adds lie outside it and do not count). Once one production type is imported, both fail as before
until a context is declared and a module root is discovered. The loaders' refusal of an empty import is unchanged, so
an empty project reaches the two rules only through `DcaArchitecture.Of`. Test: `ProjectWithoutProductionCodePassesBothGuards`,
Java `aProjectWithoutProductionCodePassesBothGuards`; the negative fixtures stay.

The loaders follow (same day): an empty import is refused only when the project has code elsewhere. Java looks at
the project's own output — the class-path directories, test output and the DCA libraries left out — and fails on a
production class outside the base package; .NET looks at the passed assemblies and fails on a type of the project
(not compiler-generated, not from a DCA library) outside the root namespace. Otherwise both load, carry a notice
(`noProductionCodeNotice()` / `NoProductionCodeNotice`) and the base test classes print it. The readings differ where
the platforms differ: Java cannot tell a sibling module's jar from a third-party jar, so a misspelt base package in a
test module without code of its own passes with the notice; .NET reads exactly the assemblies it is given. Tests:
Java `DcaArchitectureTestNoProductionCodeTest`, .NET `EmptyProjectArchitectureTest` over the source-less
`DomainCentric.ArchRules.EmptyFixture` assembly — the whole catalog through the real entry point.

Same day, a generated application starts green: a type that only starts the program is no production code. Java
`isEntryPoint(JavaClass, JavaClasses)` reads a top-level class without supertype, interface, field or nested type whose
only declared method is `public static void main(String[])` (synthetic lambda methods belong to it); .NET
`IsEntryPoint(Type)` reads the `Program` of top-level statements or a class whose only method is a static `Main`
(compiler-generated members of its body belong to it). Both decide by shape, never by a framework annotation or type.
`DCA-STR-011`/`012` read `holdsProductionCode()` / `HoldsProductionCode`, and the loaders skip entry points when they
look for production code. Tests: Java `DcaArchitectureTestEntryPointTest` over a fixture shaped like a generated
application class (shims of the framework annotation and its run method), .NET `GeneratedWebApplicationArchitectureTest`
over the unchanged `Program.cs` of `dotnet new web`; each beside a twin with one record more, where both guards fail.
The web fixtures are copied beside the tests as files, not referenced: a reference would carry the web framework onto
the test project, whose shims stand in for it by name.

## 2026-11-22 — DCA-USE-023: an output port of one use case is used by that use case only

New in both libraries with the same id, title and reading, experimental. Source: the guide's package structure ("a
port used by one use case stays with that use case, a port used by several belongs in `application/shared`"),
prompted by a judge finding that repeated across stories - a port declared in one use case's package and imported by
another. The use case package is the operation root `DCA-USE-016` and `DCA-CYC-005` already use (the deepest package
holding an operation); Java reads the dependencies from the byte code, .NET from ArchUnitNET's type dependencies.
Fixtures: Java `fixtures/usecase/sharedport/{bad,good}`, .NET `Fixtures/UseCase/SharedPort/{Bad,Good}`.

## 2026-12-11 — DCA-HEX-023, DCA-ONI-005, DCA-ONI-006: a port carries the model, the domain reaches nothing outside (WP-259)

The .NET reading of the three experimental rules `dca-archunit` gained the same day; same ids, titles and rationales,
all three single `IArchRule`s (`SelectionArchRule`) and freezable. HEX-023 reads every output-port interface through
the signature traversal of DCA-HEX-022 (`InvolvedBySignature`: inherited methods with their type arguments, property
getters, generic arguments, arrays and by-ref at any depth); reported are types assignable to `FileSystemInfo`,
`Stream`, `TextReader`, `TextWriter` or `IOException` and any type in `System.Net.Sockets..`. .NET has no throws
clause, so a declared failure is read only where it is wrapped in the return type; a path is a `string` and is not
seen. Methods of `System..` interfaces (`IDisposable.Dispose`) are not read, as Java skips `java..` supertypes.
ONI-005 selects `InDomain` (the shared kernel's domain included) and reads ArchUnitNET's dependencies plus the IL of
the type and of its compiler-generated nested types (closures, state machines), which ArchUnitNET does not load:
reported are `System.IO` types named `File*`/`Directory*`, `Path`, `DriveInfo`, `StreamReader`, `StreamWriter`,
`RandomAccess`, I/O failures, `System.IO.Pipes|MemoryMappedFiles|IsolatedStorage|Enumeration..`, `System.Net..`,
`Process`, `ProcessStartInfo`, `Stopwatch`, `Environment`, `Console`, and reads of `DateTime.Now|UtcNow|Today` and
`DateTimeOffset.Now|UtcNow`; a `TimeProvider` handed in passes as Java's `Clock` does, `System.Uri` is outside
`System.Net` and passes as `java.net.URI` does. `Stopwatch` is reported as a type, not per call: none of its members
works without the system clock. ONI-006 reads the same IL for `ReadLine`/`ReadLineAsync` on a `TextReader` or a
derived type (the compiler emits the call against `TextReader`), `Console.ReadLine`, `File.ReadLines|ReadAllLines`
(and async forms) and `MemoryExtensions.EnumerateLines` - the twin of Java's `String.lines()`. `Split`'s separator is
not read: the IL could show a literal `char`, but not a separator array or `Environment.NewLine` reliably, and the
reading stays as narrow as Java's. The shared `Hexagonal.Good` fixture reads the system clock in an event, so ONI-005
is excluded from its good-fixture run as in Java; the `Features.Compat` aggregate now takes a `TimeProvider`, because
that fixture's whole-catalog test runs experimental rules. Fixtures `Medium/{Good,Bad}`, `Outside` and `LineSplit`
(each `Good`/`Bad`).
