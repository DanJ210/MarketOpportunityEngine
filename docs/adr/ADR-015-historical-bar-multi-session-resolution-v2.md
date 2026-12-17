# ADR-015: Historical bars for multi-session structural resolution v2

- **Status:** Accepted for A.2.6 v2 Batch 1 domain contracts; Batch 1 pre-activation correction complete; Batch 2 not authorized
- **Decision:** Introduce provider-independent canonical one-minute historical bars and explicit completeness for a future, separately versioned `multi-session-structure-v2`, without changing or production-wiring the existing v1 analysis.

## Context

The existing `multi-session-structure-v1` uses canonical historical trades and the unchanged `session-swing-fractal-v1` implementation. Owner authorization establishes a separate bar-resolution architecture so future structural work can use normalized, raw, one-minute historical evidence while preserving immutable v1 behavior and A.2.5 independence.

## Decision

- `CanonicalHistoricalBar` is a Domain contract independent of provider DTOs. Prices and optional analytical measures use exact decimal values; volume and trade count use integer values.
- `historical-bar-normalization-v1` permits only raw, canonical UTC one-minute intervals using `[BarStartUtc, BarEndUtc)`. `BarEndUtc = BarStartUtc + 1 minute` and starts must align to a minute boundary. `IntervalCompletedAtUtc` is exactly `BarEndUtc`; this analytical interval-closure boundary does not claim provider publication, retrieval availability, or provider finality.
- Batch 1 review found that unrestricted control characters could make the original delimiter-separated provider/feed fields ambiguous. That is an input-encoding defect, not a SHA-256 collision. The pre-activation v1 definition is corrected rather than versioned to v2 because no adapter, scanner, persistence, or external read model had consumed the original `BarId`.
- `BarId` is the uppercase full SHA-256 digest of fixed-order canonical fields using `historical-bar-identity-encoding-v1`. Each field is encoded as `S<byte-length>:<strict-UTF-8-bytes>` and each absent optional field is encoded as the distinct `N;` marker. The complete sequence is normalization and encoding versions; normalized symbol; exact session/date; interval; invariant `G29` decimal OHLC and optional VWAP; invariant integer optional volume/trade count; provider; feed; source kind; and raw adjustment. Exact lengths remove separator, Unicode, and field-shift ambiguity.
- Required strings reject empty/whitespace-only values, leading/trailing whitespace, and invalid Unicode scalar sequences. Provenance and session identifiers otherwise preserve case, internal whitespace, Unicode code points, and control characters as material exact text. Symbol alone retains its established narrow uppercase-invariant normalization. Unicode forms are not silently normalized, and arbitrary provider/source identifiers are not case-folded.
- Volume, trade count, and VWAP remain source-material identity inputs. Null is distinct from zero; zero is valid for volume/trade count, positive for VWAP when present, and decimal scale is not material. These source fields are not automatically made inputs to a future swing/pivot algorithm.
- Retrieval time, application acceptance time, wall-clock time, persistence identity, and HTTP timing are excluded from canonical source identity.
- Historical bar prices must be positive and internally valid: high bounds open/close and low is below or equal to open/close. Invalid bars are rejected rather than rounded or repaired.
- `HistoricalBarSession` consumes authoritative `MarketSessionDefinition` boundaries, so normal sessions and early closes derive their expected interval count from the calendar rather than an assumed 390-minute day. Holiday/weekend handling remains a calendar concern; this contract does not invent sessions.
- A missing expected minute is unresolved evidence, not an authoritative no-trade minute. No zero-volume, synthetic OHLC, or previous-close carry-forward bar is generated. A session with observations and unresolved intervals is `Partial`.
- Identical material duplicate intervals are counted and deterministically deduplicated. Conflicting same-interval evidence, scope/provenance mismatch, or out-of-session bars invalidate the result and no usable bars are exposed. Out-of-order input is sorted by interval start and stable identity.
- Input is consumed incrementally rather than materialized with `ToArray`. The Domain accepts at most four submitted observations per authoritative expected interval, enough for one source observation plus bounded duplicate/conflict accounting; exceeding the session-derived limit invalidates the result explicitly and never truncates. Provider request/page/record limits remain a future adapter concern.
- Source provenance distinguishes provider, feed, source kind, adjustment policy, and normalization version. Alpaca SIP historical REST may later adapt to these strings, but the Domain contract is provider independent and does not relabel live IEX history as SIP.
- Session results are event-time bounded by an explicit `asOfUtc`. Bars are eligible only after `BarEndUtc <= asOfUtc`; those not yet interval-complete are excluded and counted as future intervals. This condition does not prove provider publication, complete coverage, or historical finality.
- `historical-bar-swing-v1` and `multi-session-structure-v2` are reserved definitions only. Batch 1 implements neither a swing algorithm nor a v2 evaluator, and does not advance `scanner-config-v20`.
- Historical provider corrections have not yet been assigned a finality/revision lifecycle. Provider finality remains unknown, no fictional finality timestamp is introduced, and conflicting material revisions invalidate the current immutable evidence rather than silently overwriting it. A provider-specific retrieval/publication/revision envelope is deferred to appropriate future provider-contract work.

## Consequences

- Batch 1 is offline and deterministic, with no provider adapter, provider call, production integration, SQL schema, API, Blazor, or scanner configuration change. `historical-bar-normalization-v1` remains the approved pre-activation version; future material identity changes after activation require normal analytical version governance.
- Existing `prior-session-context-v1`, `session-swing-fractal-v1`, and `multi-session-structure-v1` remain unchanged and coexist immutably with the new normalization contract.
- Batch 2 requires separate owner authorization before a provider adapter or any bar retrieval behavior is implemented.
- [PRODUCT_ROADMAP.md](../../PRODUCT_ROADMAP.md) records the broader v2 initiative, while [PROJECT_STATUS.md](../../PROJECT_STATUS.md) distinguishes v2 Batch 1 completion from the independently blocked v1 checkpoint.

See [ADR-011](./ADR-011-live-prior-session-historical-source.md), [ADR-012](./ADR-012-structural-significance-and-multi-session-trend.md), and [ADR-013](./ADR-013-versioned-hybrid-market-situation-evidence.md).
