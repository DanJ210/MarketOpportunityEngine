# Market Opportunity Engine

A .NET 10 modular-monolith decision-support scanner for US equities/ETFs. The application defaults to recorded fixtures and supports optional read-only Alpaca and Massive market-data adapters. It is not a broker and does not place orders.

## Current milestone

**A.2.5 Live Prior-Session Historical Context: COMPLETE. MarketSituation provenance + persistence correction: COMPLETE. A.2.6 v1 Batches 1-4: COMPLETE; Batch 5: BLOCKED. A.2.6 v2 Batch 1: COMPLETE; Batch 2 requires owner authorization. A.2.7 Structural Decision Context Batch 1: COMPLETE.** The completed-state preservation correction passes deterministic offline and hosted validation, and the 2026-12-14 live rerun preserved exact terminal D-3/D-2/D-1 v1 state. All seven v1 A.2.6 scopes still timed out without an Available assessment, so that checkpoint remains blocked; longer overall runtime does not extend its fixed 120-second historical reconstruction deadline. The v2 Batch 1 addition is an offline canonical-bar contract only and is not production-wired. Batch 1 of A.2.7 adds bounded decision-context read-model/API projections without changing Blazor, analytics, persistence, provider behavior, or decision layers. See [PROJECT_STATUS.md](./PROJECT_STATUS.md), [ADR-014](./docs/adr/ADR-014-structural-decision-context.md), [ADR-012](./docs/adr/ADR-012-structural-significance-and-multi-session-trend.md), and [ADR-015](./docs/adr/ADR-015-historical-bar-multi-session-resolution-v2.md).

The configured-universe eight-symbol run is now validated for bounded completion: **55,137/55,137** events persisted over a 600-second request, `drainStatus=Completed`, zero remaining events, exit 0, and launcher success. Warm-up concurrency defaults to two, scanner event persistence uses indexed batch-time-range identity reads, the long-lived EF context is cleared after each save, and MarketSituation candidate writes are dispatched through a bounded serial background queue. This run still saturated the 5,000-event channel during startup and reached multi-minute queue age before recovery; it proves durable delayed-mode operation, not zero-lag tracking.

### Current product usefulness

This is a validated deterministic analysis and evidence platform, not yet a calibrated end-to-end day-trading workflow. The only implemented setup detector is Momentum Continuation. The app can pin one immutable hypothetical candidate plan and describe its approach to entry, entry alignment, structural invalidation, and target geometry, but it does not yet implement a structure-pullback/swing-continuation detector or a concise post-entry hypothetical target/invalidation scenario state.

The dashboard includes separate market data, structure, prior-session, multi-session, MarketSituation, MarketReaction, TradePlan, and pre-trade-readiness views. This separation preserves analytical provenance, but candidate absence can currently dominate the overview even when useful structural context exists. [ADR-014](./docs/adr/ADR-014-structural-decision-context.md) now has an implemented, bounded read-model/API in A.2.7 Batch 1; its Blazor overview composition remains unimplemented Batch 2.

All readiness and candidate geometry describe market conditions around a hypothetical plan. The application does not know whether the user entered or exited, does not track a position, and does not place orders. Current thresholds are provisional development policy unless documented otherwise; implementation completeness is not evidence of trading profitability.

## Architecture overview

```text
Recorded fixture (default) or optional read-only adapter
  -> canonical market events
  -> bounded in-process channel for live ingestion
  -> event-time state and versioned features
     -> confirmed MarketStructure + eligible PriorSessionContext
        -> asynchronous descriptive D-1/D-2/D-3 structural assessment (live Alpaca only)
        -> separate descriptive MarketSituation assessment
           -> event-driven MarketReaction episodes + descriptive research context
     -> Momentum Continuation setup
        -> immutable opportunity and candidate TradePlan
           -> current publication-health projection
              -> tracked candidate and immutable pre-trade readiness assessments
  -> ASP.NET Core API and Blazor Interactive Server dashboard
```

The solution targets .NET 10, ASP.NET Core 10, Blazor Interactive Server, EF Core 10, and SQL Server locally / Azure SQL Database as the deployment target. Domain and analytics remain independent of provider DTOs and persistence. Blazor's circuit transport updates the UI; there is no separate application SignalR hub. See the [product roadmap](./PRODUCT_ROADMAP.md) and [docs/adr/](./docs/adr/).

## A.2.4a market situation

`market-situation-v1` describes the nearest eligible support and resistance interactions independently: approaching, testing, or crossed. It can report support and resistance simultaneously; the primary situation is the active interaction closest to its zone edge, with support winning an exact tie. The API includes the assessment in each opportunity read model, and the dashboard presents both interactions and expandable level provenance. Assessments are persisted as immutable SQL history by `20261105120000_AddMarketSituationHistory`; deterministic replay is idempotent and a conflicting write fails. See [ADR-009](./docs/adr/ADR-009-market-situation-level-interaction.md).

Correction Batch 1 separates that complete candidate universe from `CompactMarketSituationAssessment`. The compact contract references a full SHA-256 candidate-set identity, candidate counts, selected-level provenance, interaction geometry, and bounded selection evidence without embedding every losing level. Existing `MarketSituationAssessment` JSON remains the explicit legacy compatibility path. Candidate evidence is never silently truncated. See [ADR-013](./docs/adr/ADR-013-versioned-hybrid-market-situation-evidence.md).

Correction Batch 2 writes normalized candidate-set headers, deduplicated source provenance, and exact canonical members in bounded transactional batches. The compact assessment is stored with a 16 KiB safeguard and an explicit v2 envelope; legacy rows remain untouched/readable. Candidate member batching defaults to 1,000 and can be changed only through `MarketData:Persistence:MarketSituationCandidateMemberBatchSize`; it is not part of scanner analytical identity.

Correction Batch 3 keeps `ScannerState`, opportunity list/detail, symbol/current projections, MarketReaction input, and Blazor independent of the complete candidate universe. Normal MarketSituation output includes selected support/resistance provenance, interactions, candidate counts, selection evidence, and the full `CandidateSetId`, but never `EligibleLevels` or losing members; it is enforced below 32 KiB. The read-only forensic endpoint pages normalized members by immutable canonical ordinal. `Operations:MarketSituationEvidence` configures a 64-member default/maximum and a 64 KiB serialized-page ceiling. Invalid cursors/page sizes, unknown assessments, legacy normalized-evidence unavailability, and oversized pages have explicit responses.

Correction Batch 4 keeps analytical completeness separate from persistence health. Terminal scanner/report failures preserve a first abnormal outcome, request host stop, and produce a nonzero process result without `FailFast`; expected duration/operator shutdown remains zero. Development validation diagnostics contain bounded persistence latency/byte/create-reuse and queue capacity/depth/writer-wait/oldest-operational-age summaries. `Start-AlpacaValidation.ps1` classifies a run as successful only when exit code, terminal outcome, shutdown trigger, requested duration, sanitized artifacts, completed drain, and validation-success markers agree. Missing or contradictory evidence is failure. Queue capacity and channel full mode remain unchanged.

Correction Batch 5 closes the sustained-live gate with a 15-minute per-symbol/session MarketSituation refresh cadence and independent immediate application-stopping linkage. Ordinary live event/feature/opportunity persistence continues at the existing five-second cadence, reactions advance from the latest pinned assessment, provider cancellation aborts promptly, and the producer channel closes before final reconciliation. The checkpoint is complete without truncating candidates, changing queue policy, or changing the analytical definition.

Current-session levels come only from confirmed swings when current structure, price data, and retained session history are complete. Prior-session swings and high/low are eligible only from complete, usable, gap-free context with full coverage and matching provenance. Incomplete prior context contributes no levels. The assessment never predicts a hold, bounce, reversal, breakdown, rejection, breakout, or failed breakout, and does not change setup, plan geometry, publication, tracking, or readiness.

The versioned configuration keys are `Scanner:MarketSituation:TestZonePercent` and `Scanner:MarketSituation:ApproachDistancePercent`. The shipped `scanner-config-v18` defaults are 0.10% test-zone half-width and 0.25% distance from the zone edge; both are provisional development values, not market-calibrated. A level's test zone is centered on its price, and approach/crossed relevance uses the percentage distance from the active zone edge.

The reaction settings `Scanner:MarketReaction:ConfirmationDistancePercent` (0.10%) and `Scanner:MarketReaction:MaxEpisodeDurationSeconds` (300 seconds) remain in the current `scanner-config-v20`. These are provisional development defaults, not market-calibrated. Confirmation requires a later eligible trade to clear the original pinned zone edge by the configured percentage; unresolved episodes expire at the event-time duration boundary. Changing these policy values requires a new scanner configuration version.

`market-reaction-v1` classifies six reactions: `SupportHeld`, `SupportBreakdown`, `SupportReclaimed`, `ResistanceRejected`, `ResistanceBreakout`, and `ResistanceFailedBreakout`. Unresolved episodes expire by event time; unresolved episodes restored after restart become terminal `ContinuityUnknown` before new observations can advance them. `level_interaction_episode` stores controlled episode lifecycle, `market_reaction_assessment` stores immutable reaction history, and `market_reaction_research_context` stores an immutable descriptive sidecar. Health/publication ticks do not progress reactions. Support and resistance episodes may coexist; per-level interaction latches prevent duplicate starts while an interaction remains eligible. `GET /api/v1/reactions` and opportunity responses expose current projections, and the dashboard has a distinct MARKET REACTION section. The confirmation distance (0.10%) and unresolved duration (300 seconds) in `scanner-config-v20` are provisional development thresholds, not market-calibrated. Research context is not a confirmation gate; Momentum and PreTradeReadiness behavior are unchanged. See [ADR-010](./docs/adr/ADR-010-market-reaction-confirmation.md).

`multi-session-structure-v1` is provider-independent analysis over exactly D-1/D-2/D-3. Batch 1 categorically recognizes complete-session extrema and confirmed pivots recurring across at least two distinct complete sessions, forms exact-price support/resistance zones by complete-link percentage span, and classifies historical high/low trend. Batch 2 retains every pivot scalar in compact value-type arrays bounded by the existing per-session input cap. Batch 3 production-wires that exact path for live Alpaca after A.2.5 shares D-1; D-2 and D-3 are retrieved one at a time, peak raw sessions retained remains **1**, and the final bounded assessment persists immutably without raw trades or pivots. Its 16 KiB persistence envelope retains every zone and deterministically omits only additional representatives when necessary, with corresponding omission counts and a full-material conflict digest. A.2.6 is asynchronous and non-gating, so existing analysis does not wait for it and failure in D-2/D-3 does not remove A.2.5 context. Batch 4 exposes the current projection at `GET /api/v1/symbols/{symbol}/structural-context?sessionId={sessionId}` and in a separate dashboard **STRUCTURAL CONTEXT** section. The projection is provider-read-only, bounded below 32 KiB, and shows D-3/D-2/D-1 coverage, descriptive trend, significant support/resistance zones, bounded representatives, provenance, and distinct evidence/availability times. Terminal records now also retain completed session summaries and bounded stage/accounting evidence without exposing raw pivots. Long provenance can cause deterministic presentation-only representative or zone omissions, which are included in the read model's omitted counts rather than truncating exact identities. The projection never calls or recomputes historical analytics. No MarketSituation, MarketReaction, setup, TradePlan, tracking/readiness, queue, timeout, or definition-version integration was added. Separate zone-merge and structural-equality settings remain 0.10%; these are PROVISIONAL, UNCALIBRATED development values.

The separate A.2.6 v2 Batch 1 contract is the corrected pre-activation `historical-bar-normalization-v1`. It represents provider-independent raw one-minute bars with exact decimal OHLC and material optional volume/trade-count/VWAP. `BarId` uses full SHA-256 over fixed-order strict-UTF-8 length-prefixed fields and explicit null markers, preserving exact provenance case, internal whitespace, Unicode code points, and separator-like characters while applying only the established symbol uppercase normalization. Bar intervals become event-time eligible at `BarEndUtc`; this interval completion does not assert provider publication, application retrieval availability, or provider finality. Authoritative calendar bounds determine expected intervals, so early closes are represented without assuming 390 minutes. Input is bounded by expected intervals and processed incrementally without silent truncation. Missing minutes remain unresolved `Partial` evidence and are never synthesized as no-trade bars. Results account for deterministic identical duplicates, conflicting same-interval material evidence, scope/provenance mismatches, out-of-order input, unavailable observations, and future-event exclusion. This contract is offline-only: no historical bar adapter, provider access, swing algorithm, v2 evaluator, scanner integration, SQL, API, or Blazor behavior is implemented. `historical-bar-swing-v1` and `multi-session-structure-v2` are reserved, and `scanner-config-v20` is unchanged. See [ADR-015](./docs/adr/ADR-015-historical-bar-multi-session-resolution-v2.md).

## A.2.3a prior-session context

The separate `prior-session-context-v1` contract reports prior-session trade-point pivots, structural references, completeness, and feed/source provenance at `/api/v1/symbols/{symbol}/prior-context`. The dashboard labels partial-session extrema as observed values and reports session high/low/close only when full, gap-free coverage is established. Close means the last eligible trade by event time at or before session end, not an asserted official exchange close.

The recorded fixture remains the shared offline default and retains its intentionally partial fixture history. A.2.5 also production-wires the optional live Alpaca path: before a live symbol/session's first eligible analysis, the calendar adapter resolves the previous valid regular session and the historical REST adapter retrieves explicit SIP trades. Successful bounded pagination over the exact inclusive session request establishes declared full-session retrieval coverage; partial, failed, malformed, unauthenticated, non-entitled, cancelled, or timed-out retrieval never becomes usable complete context. The approved reconstructor freezes `prior-session-context-v1` for that exact current symbol/session, and the scanner falls back to honest `CurrentSessionOnly` analysis rather than delaying unrelated symbols indefinitely.

Live warm-ups are single-flight per current provider/feed/symbol/session and relevant version scope, bounded by infrastructure concurrency and timeout settings, and cancelled when a later explicit session supersedes the old scope. Raw historical trades are not persisted or retained after reconstruction. A completed warm-up may enrich MarketSituation, and its prior-level provenance can pin an ordinary MarketReaction episode, but setup, TradePlan, and readiness behavior do not change. Historical and live feeds remain distinct, so Alpaca SIP history can enrich a configured Alpaca IEX stream without relabeling that live stream as SIP. See [ADR-007](./docs/adr/ADR-007-prior-session-context.md) and [ADR-011](./docs/adr/ADR-011-live-prior-session-historical-source.md).

## A.2.3b tracked opportunity and pre-trade readiness

The scanner pins one immutable `PlanDefined` TradePlan per symbol/session as a tracked candidate (`tracked-opportunity-selection-v1`) and evaluates `pre-trade-readiness-v2` against that pinned geometry: **Unavailable**, **Suspended**, **Watching**, **Setup Forming**, **Entry Area**, **Entry Ready**, or **No Longer Actionable**, each with structured reasons and evidence. Newer recalculated plans never move a tracked candidate's entry geometry; after a terminal condition (expiry, invalidation crossed, target reached before entry, extended beyond entry, session change, or plan unavailability) a subsequent evaluation may pin the newest eligible candidate. Feed/data-health problems suspend active candidates without terminating or mutating the tracked plan. Terminal assessments and all terminal lifecycle fields remain immutable.

Readiness states describe market conditions around a candidate opportunity; they are never execution instructions and the application does not know or need the user's holdings. Entry Ready means "candidate entry conditions are aligned," not "buy/sell now." v2 uses current-session inputs only and always reports `CurrentSessionOnly`, even if complete prior context is available separately. `PriorSessionEnhanced` remains readable for historical records but requires actual material use of historical levels, not availability alone. Quote freshness is checked at the current evaluation time without changing the analytical snapshot. Live startup and health ticks persist idle expiry/session-transition lifecycle changes without waiting for another eligible analysis; expiry is timestamped at the pinned validity boundary. Session transitions use strictly later event-time observations, not guessed exchange-close times. The approach boundary `Scanner:PreTrade:ApproachDistanceRiskMultiple` is normalized by the plan's RiskPerShare; its development default (1.0) is PROVISIONAL, not market calibrated, and changing it requires a new scanner-configuration version. See [ADR-008](./docs/adr/ADR-008-tracked-opportunity-readiness.md).

## Quick start

Requirements: .NET 10 SDK and Docker Desktop.

From the repository root in PowerShell:

```powershell
docker compose up -d sqlserver
dotnet run --project src\MarketOpportunity.Web --launch-profile http
```

The `http` launch profile starts the development app at `http://localhost:5228`. Compose publishes SQL Server only on the IPv4 loopback address at `127.0.0.1,14333`, avoiding the default SQL Server host port `1433`; SQL Server still listens on `1433` inside the container. Open the app URL; the fixture scanner starts automatically. Check the API:

```powershell
Invoke-RestMethod http://localhost:5228/health
Invoke-RestMethod http://localhost:5228/api/v1/system/status
Invoke-RestMethod http://localhost:5228/api/v1/opportunities
Invoke-RestMethod 'http://localhost:5228/api/v1/symbols/AAPL/structural-context?sessionId=your-session-id'
```

The local SQL Server uses a persistent Compose volume. `docker compose down` preserves data; **do not use `docker compose down --volumes` / `down -v` unless you intend to delete that volume**. A volume is not a backup.

## Configuration

Keep the shared [`appsettings.json`](./src/MarketOpportunity.Web/appsettings.json) provider at `Fixture`. Provider selection is `MarketData:Provider` (`Fixture`, `Alpaca`, or `Massive`); credentials do not select a provider. Configuration precedence is command line, environment variables, Development User Secrets, environment-specific JSON, then shared JSON. Restart the app after changing settings.

Readiness thresholds live under the versioned scanner configuration: `Scanner:PreTrade:ApproachDistanceRiskMultiple` (must be positive) sets how close price must be to the pinned entry area, in multiples of the plan's risk per share, before Setup Forming applies. The shipped default 1.0 is a provisional development value; changing it requires a new `Scanner:Version`, which participates in readiness assessment identity. MarketSituation thresholds and their provisional defaults are described in [A.2.4a market situation](#a24a-market-situation).

Live ingestion and ordinary feature/opportunity persistence continue on the existing five-second analysis cadence. `Operations:MarketSituationRefreshIntervalSeconds` controls the separate, expensive MarketSituation candidate-set evaluation and persistence cadence; it defaults to 900 seconds (15 minutes) and accepts 1-3,600 seconds. Between refreshes, ScannerState keeps the latest completed MarketSituation assessment while MarketReaction continues processing new event batches against that pinned assessment. The first eligible analysis for each symbol/session still creates a MarketSituation assessment immediately, and every accepted market event retains the existing bounded persistence/backpressure behavior.

Select an optional provider locally through Development User Secrets. For example:

```powershell
dotnet user-secrets set "MarketData:Provider" "Alpaca" --project src\MarketOpportunity.Web
dotnet user-secrets set "Scanner:Universe:Symbols" "AAPL,MSFT" --project src\MarketOpportunity.Web
```

Store provider credentials and the explicit provider session ID in User Secrets as appropriate; never check them into source, pass them in command arguments, or expose them to browser code. User Secrets are not encrypted and are for local development only. Deployed secrets belong in Azure Key Vault. See the [provider configuration and criteria](./docs/adr/ADR-005-market-data-provider-criteria.md).

Alpaca historical infrastructure reuses `MarketData:Alpaca:ApiKey` and `SecretKey`; it does not introduce a second credential. Optional `MarketData:Alpaca:Historical` safety settings are `MaximumPages` (100), `MaximumRecords` (1,000,000), `PageSize` (10,000), and `CalendarLookbackDays` (14). `Operations:PriorSessionWarmup:TimeoutSeconds` (120) and `MaximumConcurrentWarmups` (2) bound live startup work. The lower concurrency default keeps multiple complete SIP sessions from being materialized at once during a multi-symbol startup. These are infrastructure safeguards, not analytical timeouts. The existing account's historical SIP entitlement has been demonstrated for an AAPL regular session; that does not claim every Alpaca account or plan has identical access.

## Scanner universe

Live adapters use the single comma-separated `Scanner:Universe:Symbols` setting. Entries are trimmed, uppercased, rejected if empty, and deduplicated case-insensitively while preserving first occurrence. Live mode requires a non-empty list. The fixture does not use this setting.

There is no fallback to legacy `MarketData:Alpaca:Symbols` or `MarketData:Massive:Symbols` keys. Choose and explicitly migrate the intended list before a live run; do not merge legacy lists automatically. The configured provider session ID is explicit; the application does not infer a market session from a calendar date.

## Market-data providers

- **Fixture:** offline default; uses recorded synthetic trades/quotes and does not require the live universe.
- **Alpaca:** optional market-data adapter; current provider for development/live-stream evaluation. Configure `MarketData:Alpaca:ApiKey`, `MarketData:Alpaca:SecretKey`, `MarketData:Alpaca:Feed`, and `MarketData:Alpaca:SessionId` in User Secrets. Feed entitlements and coverage are provider-defined.
- **Massive:** supported live trades/quotes adapter. Configure `MarketData:Massive:ApiKey` and `MarketData:Massive:SessionId` in User Secrets. The adapter does not currently reconnect.

Both adapters are market-data-only. Neither selects broker permissions, accesses a brokerage account, or submits orders. Alpaca reconnects after disconnect; unresolved live-stream gaps still suspend publication. For an approved live Alpaca scanner run, Batch 3 now performs bounded prior-session warm-up from explicit historical SIP before that symbol/session's first eligible analysis. It never falls back from SIP to IEX and keeps historical SIP provenance separate from the configured live feed. Massive has no A.2.5 historical warm-up capability. A historical `ReceivedTimeUtc` is the HTTP retrieval/normalization time, not an invented original market-receipt time, and is excluded from historical identity. Consult [Alpaca protocol and limitations](./docs/providers/alpaca-websocket.md) and [Massive protocol and limitations](./docs/providers/massive-websocket.md). Review [ADR-005](./docs/adr/ADR-005-market-data-provider-criteria.md) before changing provider behavior.

## Local SQL Server

The app requires SQL Server persistence. Development startup creates a clean database schema with EF Core `EnsureCreated`; if the database already exists, it applies the available reviewed migrations. Existing event/session migration behavior labels legacy rows `legacy-unknown`, rather than inferring a session.

Schema management is deliberately mixed: clean development schemas may use `EnsureCreated`; existing schemas use reviewed hand-written, idempotent migrations. The repository has no EF model snapshot or initial migration. Do not generate a model migration blindly; it may describe the entire model. Review the migration-generation strategy before changing this convention. The current TradePlan schema is introduced by an explicit migration, tracked-candidate/readiness tables (`tracked_opportunity`, `pre_trade_readiness_assessment`) by `20261101120000_AddTrackedOpportunityReadiness`, MarketSituation history by `20261105120000_AddMarketSituationHistory`, A.2.4b episode/reaction history and research context by `20261106120000_AddLevelInteractionReactionPersistence` and `20261106150000_AddMarketReactionResearchContext`, and normalized MarketSituation candidate evidence plus compact v2 assessment fields by `20261127170000_AddNormalizedMarketSituationPersistence`. See [ADR-002](./docs/adr/ADR-002-ef-sqlserver-conventions.md), [ADR-006](./docs/adr/ADR-006-immutable-trade-plan-persistence.md), [ADR-008](./docs/adr/ADR-008-tracked-opportunity-readiness.md), [ADR-009](./docs/adr/ADR-009-market-situation-level-interaction.md), [ADR-010](./docs/adr/ADR-010-market-reaction-confirmation.md), and [ADR-013](./docs/adr/ADR-013-versioned-hybrid-market-situation-evidence.md).

SQL integration tests use `MARKETOPPORTUNITY_SQL_TEST_CONNECTION` (environment variable first, then the integration-test project's User Secrets) and accept only `127.0.0.1,14333` with the exact `MarketOpportunityEngine_IntegrationTests` catalog. They must never target the development or live-validation database. Independently verify the effective connection's catalog with a read-only SQL Server query before any SQL test command; the code guard does not replace this preflight. If the dedicated catalog must be initialized on the repository's local Compose SQL Server, the explicit `sqlserver-test-init` service in the `validation` profile creates it only if absent and verifies it without dropping or resetting catalogs; it preserves the live-validation catalog setup and persistent SQL volume. Do not point that service or the tests at another SQL Server, and stop if the exact approved target cannot be confirmed. See the [historical A.2.2 guarded SQL procedure](./docs/archive/VALIDATION_HISTORY.md#milestone-a22---sql-validation-closeout-2026-10-30) only when provenance or prior behavior is relevant.

## Offline fixture mode

The fixture at `src\MarketOpportunity.Web\Fixtures\momentum-continuation.json` contains synthetic canonical trades and quotes for `MOE` and `QNT` across two explicit fixture sessions. It replays deterministically through the same analysis pipeline and persists events, feature snapshots, opportunities/evidence, configuration snapshots, and TradePlans.

To restore fixture selection locally:

```powershell
dotnet user-secrets set "MarketData:Provider" "Fixture" --project src\MarketOpportunity.Web
```

Check for higher-priority environment or command-line provider overrides before diagnosing a non-fixture launch. Credentials can remain in User Secrets; fixture mode does not use them.

## Optional live Alpaca validation

Live validation is opt-in and not needed for normal development or A.2.3. Configure Alpaca credentials and the scanner universe in Development User Secrets, and prepare the dedicated `MarketOpportunityEngine_LiveValidationTests` database using the documented safety checks. The validation launcher defaults to a 30-minute IEX run so the immediate and 15-minute MarketSituation cadences can participate before shutdown; use `-DurationSeconds` to override it within the launcher's 5-3,600-second safety range. Its synthetic test feed remains 30 seconds by default and is not exchange evidence.

```powershell
pwsh -NoProfile -File .\scripts\Start-AlpacaValidation.ps1 -Feed iex -PreflightOnly
pwsh -NoProfile -File .\scripts\Start-AlpacaValidation.ps1 -Feed iex
pwsh -NoProfile -File .\scripts\Start-AlpacaValidation.ps1 -Feed iex -ValidationSymbol AAPL
```

The launcher uses process-scoped validation configuration and does not migrate User Secrets. `-ValidationSymbol` bounds a validation run to one symbol without changing the configured universe; omit it only when the approved full-universe validation scope is intentional. Never point the launcher at the development database. For historical setup, preflight, exact-session persistence, browser, and shutdown evidence, consult the [archived A.1 validation record](./docs/archive/VALIDATION_HISTORY.md#consolidated-a1-validation-record-2026-10-29) and [Alpaca reference](./docs/providers/alpaca-websocket.md) as needed. Do not repeat provider validation simply because documentation changed.

## Tests

Offline tests and build:

```powershell
dotnet test tests\MarketOpportunity.UnitTests\MarketOpportunity.UnitTests.csproj
dotnet build MarketOpportunityEngine.sln
pwsh -NoProfile -File .\scripts\Test-AlpacaValidation.ps1
```

SQL Server integration tests require a verified dedicated test database. After following the safety guard above:

```powershell
dotnet test tests\MarketOpportunity.IntegrationTests\MarketOpportunity.IntegrationTests.csproj --filter "FullyQualifiedName~SqlServerPersistenceTests|FullyQualifiedName~ExplicitSessionMigrationTests"
dotnet test tests\MarketOpportunity.IntegrationTests\MarketOpportunity.IntegrationTests.csproj --filter FullyQualifiedName~FixtureWebApplicationTests
```

The separate Alpaca connectivity test project makes a network connection when credentials are configured; it is not part of the solution's offline unit suite. Do not run it unless explicitly validating that provider. Current status is in [PROJECT_STATUS.md](./PROJECT_STATUS.md), concise final checkpoint evidence is in [VALIDATION_SUMMARY.md](./VALIDATION_SUMMARY.md), and detailed chronological evidence is retained in the [validation archive](./docs/archive/VALIDATION_HISTORY.md).

## API

- `GET /health`
- `GET /api/v1/system/status`
- `GET /api/v1/decision-contexts` (bounded current symbol/session context, including configured symbols with no opportunity)
- `GET /api/v1/symbols/{symbol}/decision-context?sessionId={sessionId}` (`sessionId` is optional and exact when supplied)
- `GET /api/v1/opportunities`
- `GET /api/v1/opportunities/{id}`
- `GET /api/v1/reactions?symbol={symbol}&sessionId={sessionId}` (both filters are optional; returns current scanner reaction projections)
- `GET /api/v1/market-situations/{assessmentId}/candidates?afterOrdinal={ordinal}&pageSize={count}` (bounded read-only forensic evidence; `afterOrdinal=-1` starts from the first canonical member)
- `GET /api/v1/symbols/{symbol}/snapshot?sessionId={sessionId}` (`sessionId` is optional)
- `GET /api/v1/symbols/{symbol}/prior-context?sessionId={sessionId}` (`sessionId` is optional)
- `GET /api/v1/configuration/effective`

Opportunity list and detail include the immutable analytical opportunity, current publication decision/reason, candidate TradePlan, a `readiness` read model for the tracked candidate, and compact `marketSituation` plus current `marketReactions`. The normal MarketSituation shape retains selected-level provenance and candidate counts but omits the complete losing-candidate universe. `readiness` remains null when no tracked candidate exists. The reactions endpoint filters the current scanner projection by optional symbol/session and does not query historical SQL assessments. The forensic endpoint is diagnostic/read-only, pages directly from normalized immutable evidence, and does not backfill legacy rows. The snapshot endpoint returns the versioned feature snapshot, including market-structure fields. `GET /api/v1/system/diagnostics` is available only in Development when opt-in validation diagnostics are enabled; it reports bounded terminal, duration, persistence, queue, and prior-session warm-up state and is not a normal trader-facing endpoint.

The decision-context endpoints project only current in-memory evidence. They preserve exact scope and keep candidate absence secondary to data health, multi-session structure, current MarketSituation, and later reaction evidence. They are provider-free, SQL-free, bounded below 32 KiB per context, and do not create a signal, recommendation, position, or action.

## Dashboard

The dashboard at `/` shows source/feed health and coverage, a compact **SYMBOL OVERVIEW** linking each current symbol/session to its detailed analysis. In live mode the overview also retains configured universe symbols that have not completed analysis yet, showing an explicit waiting/current-session-only context rather than implying that no tracked candidate exists. The detail cards show setup classification and quality, freshness, evidence, contradictions, vetoes, and publication state/reason. **MARKET SITUATION** renders selected support/resistance, provenance, interactions, candidate counts, and a shortened audit-set indicator; it does not enumerate losing candidates. Each opportunity has a **MARKET REACTION** section showing reaction status/type, pinned level, event times, and descriptive research context; the UI explicitly states that context is not a confirmation gate or trading instruction. It also retains the primary **PRE-TRADE READINESS** section with the plain-language states Unavailable, Suspended, Watching, Setup Forming, Entry Area, Entry Ready ("Candidate entry conditions are aligned."), and No Longer Actionable, a compact explanation, and the context line. Each opportunity also keeps the **TRADE PLAN** section displaying candidate geometry and plan status. Publication health can suspend presentation without rewriting immutable setup, plan, readiness, or reaction history.

## Current analytical capabilities

- One implemented setup detector: Momentum Continuation (`momentum-continuation-v1`).
- Event-time-safe, bounded, symbol/session-isolated features and explicit data-quality behavior.
- `features-v16` market structure: `SessionPriceStructure`, `LatestConfirmedSwingHigh/Low`, `PreviousConfirmedSwingHigh/Low`, `MarketStructureStatus`, `StructureState`, swing relationships, `NearestSupportCandidate/NearestResistanceCandidate`, and distances to confirmed highs/lows.
- Versioned configuration, opportunity evidence, contradictions, vetoes, and immutable historical analysis.
- A 0–100 score describes rules-based setup quality; it is not a probability of profit.

Market structure is descriptive. Swings require later eligible trades to confirm; retained-state incompleteness can make structure insufficient. These fields do not change Momentum Continuation classification, scoring, or veto behavior.

## Current TradePlan capability

The immutable `trade-plan-v1` is derived separately from a directional opportunity and confirmed structure. It contains direction/status, entry zone/reference, numeric invalidation, structural Target 1 (Target 2 may be null), decimal risk/share, reward/share, reward/risk, evidence, provenance, and version identities. `PlanDefined` means calculable geometry—not an instruction, execution readiness, or a position state.

Plans persist in the SQL Server `trade_plan` table keyed by deterministic `PlanId`. Identical replay is idempotent; different content under the same ID fails without rewriting history. The opportunity API and dashboard expose the plan. Current publication health is separate and is not stored in historical plan geometry. Reward/risk is descriptive; no minimum reward/risk veto is implemented or authorized by this checkpoint.

## Tracked-opportunity and readiness capability

A tracked candidate pins one immutable `PlanDefined` plan per symbol/session; the association and its controlled lifecycle persist in `tracked_opportunity`, and every analysis-time readiness assessment persists immutably in `pre_trade_readiness_assessment`. Identical replay is idempotent; different content under the same ID fails without rewriting history. Active tracked candidates are restored at startup and reevaluated against current trustworthy market state; prior readiness states are never restored blindly. See [ADR-008](./docs/adr/ADR-008-tracked-opportunity-readiness.md).

## Current limitations

- A.2.3b readiness states describe market conditions only; Entry Ready is not an execution instruction, and no order/position capability exists.
- The recorded fixture produces no confirmed structure, so it yields no tracked candidates; readiness reports no tracked candidate in fixture mode.
- The `Scanner:PreTrade:ApproachDistanceRiskMultiple` default (1.0) is provisional and not market calibrated; it makes no profitability claim.
- The scanner has no `PositionContext` and cannot infer whether a user entered a trade. `MANAGE`, `TAKE PROFIT`, and `EXIT` states are not implemented.
- Breakout, VWAP reclaim/rejection, and failed-breakout setup classifiers are not implemented. A.2.4a reports descriptive approaching/testing/crossed support and resistance; A.2.4b separately classifies the six approved mechanical reactions without changing setup or readiness. Reaction research context is descriptive and does not label outcomes or imply profitability.
- A.2.5 historical warm-up enriches live Alpaca analysis only; there is no general historical event-read API, historical SQL cache, live-gap backfill, outcome labeling, backtesting, ML, or ONNX inference.
- Raw vendor payloads are not persisted; normalized-event retention has occurred for local evaluation. See [ADR-004](./docs/adr/ADR-004-market-event-retention.md) before sustained research/backtesting/model-training use.
- Live Alpaca warm-up uses provider calendar/history; Massive has neither historical warm-up nor reconnect behavior, and no provider has live historical gap recovery.
- No Azure deployment infrastructure or production migration orchestration.
- No broker integration or order execution.

## Documentation map

- [README.md](./README.md): application overview, setup, current capabilities, and limitations.
- [PROJECT_STATUS.md](./PROJECT_STATUS.md): authoritative current implementation checkpoint, completed milestones, latest status, blockers, and next approval gate.
- [PRODUCT_ROADMAP.md](./PRODUCT_ROADMAP.md): durable product direction, architecture, principles, and future roadmap.
- [VALIDATION_SUMMARY.md](./VALIDATION_SUMMARY.md): concise final evidence for completed checkpoints.
- [docs/adr/](./docs/adr/): durable architecture decisions (ADR-001 through ADR-011).
- [docs/providers/](./docs/providers/): provider protocol references and current adapter limitations.
- [docs/archive/VALIDATION_HISTORY.md](./docs/archive/VALIDATION_HISTORY.md): detailed chronological validation, troubleshooting, and superseded-checkpoint archive; not routine development context.
- [scripts/](./scripts/): opt-in live validation tooling.

## Copilot CLI workflows

The repository includes two project-level Copilot customizations:

- `.github/skills/checkpoint-closeout/SKILL.md` (`checkpoint-closeout`) makes an approved batch or checkpoint closeout follow the same acceptance boundary, focused validation, SQL guards, evidence, and documentation reconciliation. Invoke it with a prompt such as `Use the checkpoint-closeout skill to validate and close Batch 5 without changing live settings.`
- `.github/agents/market-validation.agent.md` (`market-validation`) provides a read-only validation specialist for focused tests, guarded SQL checks, builds, hosted evidence, authorized live-launcher evidence, and status contradictions. Select it with `/agent` or name it directly in a prompt.

Neither customization authorizes a roadmap item or a live provider run by itself. The existing architectural approval and configuration safeguards still apply.
