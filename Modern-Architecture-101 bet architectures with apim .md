# Bet Platform Architecture v2 (Production Grade)

## 1. Scope
This document defines a production-ready architecture for a betting platform that supports web, mobile, and B2B operator integrations.

Primary goals:
- Correctness first for money movement and bet lifecycle.
- High availability and low latency for bet placement.
- Strong auditability and compliance by jurisdiction.
- Independent scaling for non-critical domains.

Non-goals:
- Vendor-specific implementation details.
- UI/UX design.

## 2. Architecture Strategy
Use a **transactional core + event-driven satellites** model.

Reasoning:
- The highest-risk path is `place bet -> reserve funds -> settle winnings`.
- This path requires strong consistency and deterministic outcomes.
- A pure microservices split too early increases distributed transaction complexity.

The platform is split into:
- **Edge and Product API layer** for external access control and product contracts.
- **Transactional Core** for the critical write path.
- **Satellite services** for async and independently scalable concerns.

## 3. High-Level Topology
1. Clients call the public endpoint through API management.
2. API management enforces auth, rate limits, WAF, and product policies.
3. Product API routes requests to core and satellite domains.
4. Transactional core commits business state and writes outbox events atomically.
5. Event bus distributes domain events to satellite services.
6. Reporting and analytics consume events without impacting the critical path.

## 4. Domain Boundaries and Ownership
### 4.1 Transactional Core (single deployable or tightly-coupled modules)
- Betting domain: ticket lifecycle, acceptance, cancellation.
- Ledger domain: immutable double-entry accounting, balance projections.
- Settlement domain: grade outcomes, post win/loss/refund entries.
- Idempotency domain: key registry and dedupe for all monetary commands.

### 4.2 Satellite Services (independently deployable)
- Trading/Odds service: odds ingestion, market state, pricing snapshots.
- Risk and Fraud service: liability limits, behavioral checks, anomaly detection.
- Compliance service: KYC, AML workflow, jurisdiction controls, responsible gambling.
- Payments service: PSP adapters, deposit/withdrawal orchestration.
- Bonus service: promotions, free bets, loyalty rules.
- Notification service: email/SMS/push.
- Reporting and Reconciliation service: finance reports, audit extracts, BI feeds.
- Operator Integration service: partner APIs, mapping and transformation.
- Catalog service: games/events/markets metadata.
- Identity service: player identity, auth federation, session claims.

## 5. API Management and Gateway Responsibilities
Avoid duplicated responsibility between API Gateway and API Management.

Recommended split:
- **API Management (public edge)**:
  - API product lifecycle, subscription keys, partner onboarding.
  - OAuth2/JWT validation, mTLS for operators, WAF and IP rules.
  - Global throttling, quotas, schema validation, request/response logging.
  - Versioning policy and deprecation controls.
- **Product API/BFF (internal edge)**:
  - Channel-specific response shaping.
  - Backend composition for read scenarios.
  - No ownership of core domain decisions.

## 6. Data Ownership and Consistency Model
- Each domain owns its data store.
- No direct cross-service database access.
- Ledger is append-only and immutable.
- Balance is a projection from ledger entries.

Consistency rules:
- Critical writes are strongly consistent inside the transactional core.
- Cross-domain propagation is eventually consistent via events.
- Every command that can affect money requires an idempotency key.

Required patterns:
- Outbox pattern for reliable event publication.
- Inbox/dedupe pattern for consumers.
- Retry with backoff and dead-letter queues.
- Versioned event contracts with backward compatibility.

## 7. Critical Flow: Place Bet
### 7.1 Synchronous path (single transaction in core)
1. Client sends `PlaceBet` with idempotency key.
2. Product API authenticates and applies coarse validation.
3. Core validates player/account state and market snapshot version.
4. Core writes:
   - Bet ticket record.
   - Ledger reservation entries (debit hold).
   - Outbox events (`BetPlacedV1`, `FundsReservedV1`).
5. Transaction commits.
6. Client receives accepted/rejected response with deterministic reason codes.

### 7.2 Asynchronous follow-up
1. Outbox publisher emits events to bus.
2. Risk/Compliance may flag ticket for manual review.
3. Notification sends confirmation.
4. Reporting updates operational dashboards.

## 8. Critical Flow: Settlement
1. Trading/Odds publishes result event (`MarketSettledV1`).
2. Settlement module computes outcome using ticket snapshot rules.
3. Core posts ledger entries:
   - Release reserve.
   - Credit winnings or post loss.
4. Core emits `BetSettledV1` and `LedgerPostedV1`.
5. Payout workflow triggers only when withdrawal conditions are met.

## 9. Failure Handling and Determinism
- Duplicate requests return the original result via idempotency replay.
- Partial failures are recovered from durable state and event replay.
- External dependencies do not block core commit path.
- Manual compensation is forbidden for ledger mutation; use explicit reversal entries only.

## 10. Security and Compliance Controls
- PII encryption at rest and in transit.
- Tokenized payment data; card data isolated behind PSP.
- Immutable audit trail for all player and operator actions.
- Jurisdiction policy engine for geo restrictions and product rules.
- Responsible gambling controls:
  - Deposit limits.
  - Loss limits.
  - Session limits.
  - Self-exclusion enforcement.

## 11. Observability and Operations
Mandatory telemetry:
- Correlation ID across edge, core, and events.
- Distributed tracing for every command.
- Business metrics:
  - Bet acceptance rate.
  - Time to settle.
  - Ledger reconciliation delta.
  - Failed idempotency ratio.
- Technical metrics:
  - p50/p95/p99 latency.
  - Error rates by domain.
  - Queue lag and dead-letter counts.

Runbooks:
- Settlement delay runbook.
- Reconciliation mismatch runbook.
- PSP outage runbook.
- Operator API degradation runbook.

## 12. Availability, SLOs, and DR Targets
Example production targets:
- Bet placement API availability: 99.95%.
- Place-bet latency: p95 <= 250 ms under normal load.
- Settlement completion: 99% within 60 seconds after official result.
- Ledger RPO: 0 for committed transactions.
- Core RTO: <= 30 minutes.

Multi-region strategy:
- Core write path active-passive (or single-writer) to avoid split-brain on money state.
- Read-heavy and async domains active-active where possible.

## 13. CI/CD and Quality Gates
- Trunk-based development with short-lived branches.
- Contract tests for all public APIs and domain events.
- Consumer-driven contract validation before deploy.
- Automated schema compatibility checks.
- Canary deployment and progressive rollout.
- Feature flags for risky functional toggles.

Release gates for core domains:
- Deterministic replay test suite passes.
- Ledger invariants test suite passes.
- Reconciliation simulation passes.

## 14. Reference Repository Structure (Clear Decomposition)
### 14.1 Service Decomposition Map
| Bounded Context | Deployable Unit | Primary Ownership | Notes |
| --- | --- | --- | --- |
| Public Edge | `edge/apim` | API Product Team | Partner onboarding, plans, quotas, auth policy, version lifecycle |
| Channel API | `edge/product-api` | Product API Team | Web/mobile/B2B endpoint shaping and request orchestration |
| Transactional Core | `core-platform` | Core Betting Team | Strong consistency for `Betting`, `Ledger`, `Settlement`, `Idempotency` |
| Trading/Odds | `services/trading-odds-service` | Trading Team | Odds ingestion, pricing snapshots, market state |
| Risk/Fraud | `services/risk-fraud-service` | Risk Team | Liability rules and fraud detection |
| Compliance | `services/compliance-service` | Compliance Team | KYC/AML, jurisdiction and responsible gambling controls |
| Payments | `services/payments-service` | Payments Team | PSP orchestration for deposit/withdrawal |
| Promotions | `services/bonus-service` | CRM/Promotions Team | Bonuses, free bets, loyalty |
| Notifications | `services/notification-service` | Comms Team | Email/SMS/push delivery |
| Reporting/Reconciliation | `services/reporting-reconciliation-service` | Data/Finance Team | Regulatory and finance reporting, reconciliations |
| Operator Integrations | `services/operator-integration-service` | Integrations Team | External operator adapters and mappings |
| Catalog | `services/catalog-service` | Content Team | Games/events/market metadata |
| Identity | `services/identity-service` | Identity Team | Authentication, profile, claims |

### 14.2 Repository Tree
```text
/bet-platform
|-- BetPlatform.slnx
|-- edge
|   |-- apim
|   |   |-- products
|   |   |-- policies
|   |   `-- versions
|   `-- product-api
|       |-- src
|       |   |-- Channels
|       |   |-- Contracts
|       |   `-- Composition
|       `-- tests
|
|-- core-platform
|   |-- src
|   |   |-- Betting
|   |   |-- Ledger
|   |   |-- Settlement
|   |   `-- Idempotency
|   |-- db
|   |   |-- migrations
|   |   `-- seeds
|   `-- tests
|       |-- unit
|       |-- integration
|       `-- replay-invariants
|
|-- services
|   |-- trading-odds-service
|   |   |-- api
|   |   |-- app
|   |   |-- domain
|   |   `-- infra
|   |-- risk-fraud-service
|   |-- compliance-service
|   |-- payments-service
|   |-- bonus-service
|   |-- notification-service
|   |-- reporting-reconciliation-service
|   |-- operator-integration-service
|   |-- catalog-service
|   `-- identity-service
|
|-- contracts
|   |-- openapi
|   `-- events
|
|-- infra
|   |-- terraform
|   |-- helm
|   `-- pipelines
|
`-- docs
    |-- adr
    `-- runbooks
```

### 14.3 Standard Template for Every Service
This template applies to every deployable under `/services/*`.

```text
/services/<service-name>
|-- api
|   |-- http
|   |-- grpc
|   |-- contracts
|   `-- mapping
|-- app
|   |-- commands
|   |-- queries
|   |-- workflows
|   `-- ports
|-- domain
|   |-- aggregates
|   |-- entities
|   |-- value-objects
|   |-- services
|   `-- events
|-- infra
|   |-- persistence
|   |-- messaging
|   |-- clients
|   `-- config
|-- tests
|   |-- unit
|   |-- integration
|   |-- contract
|   `-- performance
`-- README.md
```

#### 14.3.1 Service Specializations
| Service | Uses Standard Template | Required Specialization |
| --- | --- | --- |
| `services/trading-odds-service` | Yes | `app/ingestors`, `domain/pricing`, `infra/feed-connectors` |
| `services/risk-fraud-service` | Yes | `app/rules-engine`, `domain/liability`, `infra/model-serving` |
| `services/compliance-service` | Yes | `app/cases`, `domain/policies`, `infra/regulatory-connectors` |
| `services/payments-service` | Yes | `api/webhooks`, `infra/psp-adapters`, `app/settlement-jobs` |
| `services/bonus-service` | Yes | `app/campaigns`, `domain/eligibility`, `infra/scheduler` |
| `services/notification-service` | Yes | `infra/providers`, `app/templates`, `app/dispatch` |
| `services/reporting-reconciliation-service` | Yes | `app/etl`, `app/reconciliation`, `infra/warehouse-connectors` |
| `services/operator-integration-service` | Yes | `api/partner`, `infra/adapters`, `app/mappings` |
| `services/catalog-service` | Yes | `app/importers`, `domain/catalog-versioning`, `infra/feed-sync` |
| `services/identity-service` | Yes | `api/oauth`, `app/tokens`, `infra/identity-providers` |

### 14.4 Dependency Matrix (Who Can Call Whom)
Any synchronous dependency not listed below is forbidden.

#### 14.4.1 Synchronous Call Matrix
| Source | Allowed Target | Interface/Protocol | Purpose |
| --- | --- | --- | --- |
| `edge/apim` | `edge/product-api` | HTTPS OpenAPI (`/v1/*`) | Public entry point, policy enforcement |
| `edge/product-api` | `core-platform` | gRPC (`BetCommandApi`, `LedgerQueryApi`, `SettlementQueryApi`) | Core commands and critical reads |
| `edge/product-api` | `services/catalog-service` | REST (`CatalogReadApi`) | Read-only market/catalog views |
| `edge/product-api` | `services/identity-service` | REST/gRPC (`IdentityReadApi`) | Profile and claim enrichment |
| `edge/product-api` | `services/operator-integration-service` | REST (`OperatorFacadeApi`) | Partner-specific API translation |
| `services/payments-service` | `core-platform` | gRPC (`PaymentPostingApi`) | Post verified deposit/withdraw outcomes |
| `services/operator-integration-service` | `core-platform` | gRPC (`PartnerBetCommandApi`) | Partner bet commands via controlled facade |

#### 14.4.2 Event Contract Matrix
| Event Contract | Publisher | Consumers |
| --- | --- | --- |
| `MarketSnapshotPublishedV1` | `services/trading-odds-service` | `core-platform`, `services/reporting-reconciliation-service` |
| `MarketSettledV1` | `services/trading-odds-service` | `core-platform`, `services/reporting-reconciliation-service` |
| `BetPlacedV1` | `core-platform` | `services/risk-fraud-service`, `services/compliance-service`, `services/bonus-service`, `services/notification-service`, `services/reporting-reconciliation-service`, `services/operator-integration-service` |
| `BetRejectedV1` | `core-platform` | `services/notification-service`, `services/reporting-reconciliation-service`, `services/operator-integration-service` |
| `FundsReservedV1` | `core-platform` | `services/reporting-reconciliation-service` |
| `BetSettledV1` | `core-platform` | `services/bonus-service`, `services/notification-service`, `services/reporting-reconciliation-service`, `services/operator-integration-service` |
| `LedgerPostedV1` | `core-platform` | `services/payments-service`, `services/reporting-reconciliation-service` |
| `WithdrawalRequestedV1` | `core-platform` | `services/payments-service`, `services/compliance-service` |
| `DepositSettledV1` | `services/payments-service` | `core-platform`, `services/notification-service`, `services/reporting-reconciliation-service` |
| `WithdrawalSettledV1` | `services/payments-service` | `core-platform`, `services/notification-service`, `services/reporting-reconciliation-service` |
| `WithdrawalFailedV1` | `services/payments-service` | `core-platform`, `services/notification-service`, `services/reporting-reconciliation-service` |
| `AccountRestrictedV1` | `services/compliance-service`, `services/risk-fraud-service` | `core-platform`, `edge/product-api`, `services/identity-service` |
| `KycStatusChangedV1` | `services/compliance-service` | `core-platform`, `services/payments-service` |
| `SessionRevokedV1` | `services/identity-service` | `edge/product-api`, `services/operator-integration-service` |

#### 14.4.3 Enforcement Rules
1. Internal synchronous calls must use only the interfaces listed in `14.4.1`.
2. Asynchronous integrations must use versioned contracts from `/contracts/events`.
3. Direct database access across deployables is forbidden.
4. Architecture tests in CI must fail on unauthorized dependencies.

### 14.5 Architecture Test Policy Snippet (.NET)
Use architecture tests as a mandatory CI gate, not as optional documentation.

Reference implementation in this repository:
- `tests/ArchitectureTests/ArchitectureTests.csproj`
- `tests/ArchitectureTests/ArchitecturePolicy.cs`
- `tests/ArchitectureTests/DependencyPolicyTests.cs`
- `tests/ArchitectureTests/README.md`
- `.github/workflows/architecture-tests.yml`
- `infra/pipelines/architecture-tests.yml`

Policy:
1. `edge/product-api` can depend on contracts and typed clients, but not service internals.
2. `core-platform` cannot depend on any `/services/*` implementation assembly.
3. Services cannot directly depend on other service implementation assemblies.
4. Only `contracts/*` packages are allowed as cross-boundary shared dependencies.

Example test project package:
```xml
<PackageReference Include="NetArchTest.Rules" Version="1.3.2" />
<PackageReference Include="xunit" Version="2.9.2" />
<PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
```

Example dependency policy test (`tests/ArchitectureTests/DependencyPolicyTests.cs`):
```csharp
using System;
using System.Linq;
using System.Reflection;
using NetArchTest.Rules;
using Xunit;

namespace BetPlatform.ArchitectureTests;

public sealed class DependencyPolicyTests
{
    // Replace with your real root namespaces/assemblies.
    private const string ProductApiNs = "BetPlatform.Edge.ProductApi";
    private const string CoreNs = "BetPlatform.CorePlatform";
    private const string ServicesRootNs = "BetPlatform.Services";

    private static readonly Assembly ProductApiAssembly = typeof(BetPlatform.Edge.ProductApi.Program).Assembly;
    private static readonly Assembly CoreAssembly = typeof(BetPlatform.CorePlatform.AssemblyMarker).Assembly;
    private static readonly (Assembly Assembly, string NamespacePrefix)[] ServiceAssemblies =
    {
        (typeof(BetPlatform.Services.TradingOdds.AssemblyMarker).Assembly, "BetPlatform.Services.TradingOdds"),
        (typeof(BetPlatform.Services.RiskFraud.AssemblyMarker).Assembly, "BetPlatform.Services.RiskFraud"),
        (typeof(BetPlatform.Services.Compliance.AssemblyMarker).Assembly, "BetPlatform.Services.Compliance"),
        (typeof(BetPlatform.Services.Payments.AssemblyMarker).Assembly, "BetPlatform.Services.Payments"),
        (typeof(BetPlatform.Services.Bonus.AssemblyMarker).Assembly, "BetPlatform.Services.Bonus"),
        (typeof(BetPlatform.Services.Notification.AssemblyMarker).Assembly, "BetPlatform.Services.Notification"),
        (typeof(BetPlatform.Services.ReportingReconciliation.AssemblyMarker).Assembly, "BetPlatform.Services.ReportingReconciliation"),
        (typeof(BetPlatform.Services.OperatorIntegration.AssemblyMarker).Assembly, "BetPlatform.Services.OperatorIntegration"),
        (typeof(BetPlatform.Services.Catalog.AssemblyMarker).Assembly, "BetPlatform.Services.Catalog"),
        (typeof(BetPlatform.Services.Identity.AssemblyMarker).Assembly, "BetPlatform.Services.Identity")
    };

    [Fact]
    public void ProductApi_MustNotDependOn_ServiceImplementations()
    {
        var forbidden = new[]
        {
            "BetPlatform.Services.RiskFraud",
            "BetPlatform.Services.Compliance",
            "BetPlatform.Services.Payments",
            "BetPlatform.Services.Bonus",
            "BetPlatform.Services.Notification",
            "BetPlatform.Services.ReportingReconciliation",
            "BetPlatform.Services.TradingOdds",
            "BetPlatform.Services.OperatorIntegration",
            "BetPlatform.Services.Catalog",
            "BetPlatform.Services.Identity"
        };

        var result = Types.InAssembly(ProductApiAssembly)
            .That().ResideInNamespace(ProductApiNs)
            .ShouldNot().HaveDependencyOnAny(forbidden)
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join(Environment.NewLine, result.FailingTypeNames));
    }

    [Fact]
    public void CorePlatform_MustNotDependOn_ServiceImplementations()
    {
        var result = Types.InAssembly(CoreAssembly)
            .That().ResideInNamespace(CoreNs)
            .ShouldNot().HaveDependencyOn($"{ServicesRootNs}.")
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join(Environment.NewLine, result.FailingTypeNames));
    }

    [Fact]
    public void Services_MustNotDependOn_OtherServiceImplementations()
    {
        var allServiceNamespaces = ServiceAssemblies
            .Select(x => x.NamespacePrefix)
            .ToArray();

        foreach (var service in ServiceAssemblies)
        {
            var forbidden = allServiceNamespaces
                .Where(ns => !string.Equals(ns, service.NamespacePrefix, StringComparison.Ordinal))
                .ToArray();

            var result = Types.InAssembly(service.Assembly)
                .That().ResideInNamespace(service.NamespacePrefix)
                .ShouldNot().HaveDependencyOnAny(forbidden)
                .GetResult();

            Assert.True(
                result.IsSuccessful,
                $"{service.Assembly.GetName().Name}:{Environment.NewLine}{string.Join(Environment.NewLine, result.FailingTypeNames)}");
        }
    }
}
```

Minimal CI gate example:
```bash
dotnet restore
dotnet build --configuration Release
dotnet test tests/ArchitectureTests/ArchitectureTests.csproj --configuration Release --no-build
```

Hardening guidance:
1. Keep one `AssemblyMarker` class per deployable assembly for reliable discovery.
2. Split tests by bounded context so failures are obvious.
3. Fail pull requests on any architecture test failure.
4. Version and review policy changes via ADR updates.
5. Run CI with `ARCH_TEST_STRICT_TARGETS=true` and set `ARCH_TEST_ASSEMBLY_ROOT` to repo root.

## 15. Architecture Decision Records to Add
- ADR-001: Transactional core chosen over full microservices for critical monetary path.
- ADR-002: Immutable double-entry ledger model.
- ADR-003: Outbox/inbox and idempotency policy.
- ADR-004: API management boundary and public API versioning policy.
- ADR-005: Active-passive strategy for monetary write path.

## 16. Migration Plan (Incremental)
1. Establish API management standards and versioned contracts.
2. Implement ledger + betting + settlement as transactional core.
3. Add outbox/event backbone and move reporting/notification to async consumers.
4. Extract satellite domains by bounded context and load profile.
5. Introduce partner sandbox and operator onboarding automation.

This sequence reduces delivery risk while keeping a clean path to broader service decomposition.
