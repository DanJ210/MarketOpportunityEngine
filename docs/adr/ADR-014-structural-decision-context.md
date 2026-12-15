# ADR-014: Structural Decision Context

- **Status:** Accepted for A.2.7 Batch 1 projection/API; Batch 2 Blazor composition NOT IMPLEMENTED
- **Decision:** Replace readiness absence as the primary symbol summary with a bounded, projection-only Structural Decision Context that composes existing descriptive evidence without creating a trading decision, signal, score, probability, or analytical dependency. Batch 1 authorizes the application read model and API only.

## Context

The current symbol overview makes `NO TRACKED CANDIDATE` the primary status when no eligible plan is pinned. That is technically true but product-incomplete: a symbol can still have trustworthy current data, valid multi-session structure, a MarketSituation interaction, and a MarketReaction while having no Momentum setup or tracked TradePlan. The absence of a tracked candidate should therefore describe one optional downstream state, not hide the structural context the scanner can support.

## Decision

- Structural Decision Context is a **current-state read model only**. It reads existing `ScannerState`; it does not persist, recompute, wait for a provider, generate setup logic, or mutate another analytical layer.
- The read model is keyed by exact symbol and explicit current session. A response remains unavailable or current-session-only when its referenced evidence is not valid for that same scope.
- The composed presentation order is:
  1. feed, freshness, completeness, and unresolved-gap health;
  2. A.2.6 three-session historical structural trend and significant zones;
  3. current MarketSituation interaction with eligible levels;
  4. later event-time MarketReaction;
  5. current Opportunity and publication state;
  6. pinned TradePlan and PreTradeReadiness, when one exists.
- Each section remains an independent evidence statement with its own version, status, reason, event time, and provenance. Composition cannot make A.2.6 become a MarketSituation input, reaction input, setup detector, score/veto, TradePlan value, readiness gate, or `EntryReady` gate.
- Structural Decision Context has no confidence, quality aggregation, probability, expected return, recommendation, rank, BUY/SELL/EXIT action, or position/account awareness.
- Overview text is selected by deterministic precedence:
  - data health is primary when current analysis is suspended, stale, incomplete, or gap-affected;
  - a warming structural projection remains secondary to valid current-session analysis;
  - otherwise, an Available A.2.6 trend is the primary structural summary;
  - the nearest active MarketSituation becomes the primary secondary line when A.2.6 is non-Available or has no qualifying zones;
  - MarketReaction supplies an event-time outcome line without replacing the pinned structural evidence;
  - Opportunity, publication, candidate tracking, and readiness appear as separate downstream status.
- A symbol with no tracked candidate may therefore read, for example, `BULLISH · 3 COMPLETE SESSIONS`, with secondary `Testing support` and `No Momentum setup / no candidate plan pinned`. It must not read as a recommendation.
- Candidate absence is standardized as `No eligible candidate plan is pinned for tracking.` It is explanatory and remains secondary in overview, detail, API summaries, and accessibility labels.
- The primary dashboard surface is symbol/session context, not opportunity ownership. A context card may exist without an Opportunity result. Opportunity details remain reachable, and an existing tracked candidate never loses its pinned `PlanId` or geometry.
- The API shape must be bounded. A normal projection should serialize current summaries, counts, bounded representatives, and provenance rather than raw events, compact pivot arrays, complete candidate universes, SQL history, or provider DTOs. It should reuse the existing structural 32 KiB operational boundary unless a later ADR approves a separate limit.
- Availability and failure are explicit. A structural section may be `Available`, `Warming`, `Insufficient`, `Partial`, `Unavailable`, `Invalid`, `Cancelled`, or provider failed; no unavailable section is presented as complete, and no missing A.2.6 result disables valid current-session evidence.
- UI implementation must preserve accessible names, disclosure controls, deterministic text, and bounded DOM size. It must keep MARKET SITUATION, MARKET REACTION, TRADE PLAN, and PRE-TRADE READINESS visibly distinct from the composed summary.

## Proposed contract

```text
StructuralDecisionContextReadModel
  Symbol
  CurrentSessionId
  PrimaryStatus
  DataHealth
  MultiSessionStructureSummary
  MarketSituationSummary
  MarketReactionSummaries
  OpportunitySummary
  CandidateTrackingSummary
  ReadinessSummary
  AsOfUtc
  UpdatedAtUtc
  ProvenanceSummary
```

`PrimaryStatus` is presentation vocabulary derived deterministically from the precedence rules above; it is not an analytical enum and does not enter any identity, persistence record, or trading rule.

## Consequences

- The user can understand what the engine currently knows even when no candidate plan exists.
- The primary experience remains descriptive and symbol/session based, while candidate tracking becomes an optional downstream fact.
- Existing analytical, persisted, and deterministic identities remain unchanged.
- Batch 1 must add focused precedence/API tests, preserve no-opportunity access, prove bounded serialization, and add no BUY/SELL action. A separate Blazor batch remains responsible for DOM behavior and replacing the dashboard overview.
- This proposal does not authorize implementation, calibration, new setup logic, role reversal, position/account state, broker/order integration, or A.2.6 model changes.

## Sequence

1. Complete or explicitly block A.2.6 Batch 5 with the bounded terminal diagnostic evidence.
2. Implement the approved Batch 1 projection/API with equivalence and boundedness tests.
3. Close Batch 1 independently without claiming the Blazor UX is complete.
4. Approve and implement Batch 2 for the Blazor context summary while retaining the existing detailed sections.
5. Validate no-candidate, pending, failure, Available trend, support/resistance, reaction, and tracked-readiness cases across the separate batches.

See [ADR-009](./ADR-009-market-situation-level-interaction.md), [ADR-010](./ADR-010-market-reaction-confirmation.md), [ADR-012](./ADR-012-structural-significance-and-multi-session-trend.md), [ADR-013](./ADR-013-versioned-hybrid-market-situation-evidence.md), [PROJECT_STATUS.md](../../PROJECT_STATUS.md), and [PRODUCT_ROADMAP.md](../../PRODUCT_ROADMAP.md).
