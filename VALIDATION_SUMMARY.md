# Validation Summary

This document records concise final evidence for completed milestone-level capabilities. It is not a chronological log. Detailed attempts, failures, troubleshooting, SQL/browser provenance, and superseded checkpoints remain in [docs/archive/VALIDATION_HISTORY.md](./docs/archive/VALIDATION_HISTORY.md). Current status and blockers remain authoritative in [PROJECT_STATUS.md](./PROJECT_STATUS.md).

## MarketSituation Provenance + Persistence Correction

- **Status:** Correction Batches 1-5 COMPLETE. The MarketSituation provenance + persistence corrective checkpoint is COMPLETE.
- **Capability validated:** Complete canonical candidate evidence is separated from a compact `market-situation-persistence-v2` selected result, then persisted through immutable normalized candidate-set, source, and member tables. The full SHA-256 identity is order independent/content sensitive; compact output retains selected provenance and reaction-equivalent geometry; legacy v1 rows remain readable/untouched.
- **Batch 1 evidence:** Candidate/compact/identity/equivalence/collision/reaction compatibility tests passed **24/24**. The synthetic **100,005-candidate** case completed with a **2,600-byte** compact analytical assessment; the simultaneous interaction case measured **3,992 bytes**.
- **Batch 2 evidence:** Persistence mapping/size tests passed **6/6**; clean/existing/legacy/rerun migration tests **2/2**; v2 SQL round-trip/replay/conflict/atomicity tests **4/4**. A **100,005-member** write used **101 batches of 1,000**, completed normalized persistence plus verification in **26.363 seconds**, and produced a **4,065-byte** compact SQL payload. Legacy/MarketReaction SQL regressions passed **18/18**, full guarded integrations **58/58**, full offline units **540/540**, and build **0 warnings/errors**.
- **Batch 3 evidence:** Compact current/read models no longer retain or serialize losing candidates. The normal MarketSituation contribution measured **3,463 bytes** for one candidate and **3,473 bytes** for **100,005 candidates**, with an enforced 32 KiB bound. Hosted opportunity JSON measured **12,894 / 12,904 bytes**. A 64-member forensic page measured **30,980 bytes** from the normalized 100,005-member set under the 64 KiB bound; canonical ordinal paging, selected-member lookup, legacy unavailability, and API 400/404/409/413 paths passed. Hosted API/Blazor tests passed **21/21**, full guarded integrations **62/62**, and full offline units **542/542**.
- **Batch 4 evidence:** First terminal failure is preserved; abnormal persistence/application/background-service outcomes set a nonzero exit code, while duration and requested shutdown remain zero. Development diagnostics expose bounded persistence totals/maxima, candidate-set create/reuse counts, channel capacity/current/max depth, writer waits, oldest operational enqueue-attempt age, warm-up summaries, terminal outcome, duration gate, and validation success. Launcher offline interception passed **23/23**, including exit-0/application-failure, missing/malformed diagnostics, duration shortfall, contradictory evidence, and artifact failures. Focused suites **73/73**, hosted diagnostics **5/5**, full units **546/546**, full guarded integrations **63/63**, and build **0 warnings/errors**.
- **Batch 5 offline evidence:** Focused corrective tests passed **80/80**, full offline units **546/546**, migration tests **2/2**, normalized v2 persistence **6/6**, full guarded integrations **64/64**, and launcher failure injection **23/23**. A 100,005-candidate create/reuse test used **101** batches, measured **12.217 s / 4.248 s**, retained a **4,065-byte** compact assessment, and returned a **30,980-byte** 64-member forensic page. A sustained SQL-backed host processed **16/16** events in **4** writes with **0 failures**, **207.143 ms** maximum MarketSituation persistence latency, max queue depth **4/5,000**, **0** writer waits, **226.325 ms** max operational queue age, and final depth **0**. The dedicated SQL inspection found no oversized v2 assessment, incomplete set, orphan/incomplete assessment reference, or raw-historical table.
- **Batch 5 live evidence:** The final 2026-12-02 regular-session **600-second / AAPL-only** run observed **600.896 seconds**, produced/accepted/dequeued/analyzed/acknowledged **3,750 / 3,750 / 3,750 / 3,750 / 3,750** events, completed **86** persistence batches, reached maximum channel depth **507 / 5,000**, and recorded **0** backpressure waits, duplicates, processing failures, persistence failures, or remaining events. It performed one successful MarketSituation refresh with **174,509 members in 175 batches**, **50.161 seconds** maximum persistence latency, and a **4,263-byte** compact assessment. Provider disconnect was cancellation-driven; final drain was `Completed`; terminal outcome was `ValidationDurationReached`, exit code 0, validation successful, and the launcher succeeded.
- **Boundary:** No candidate truncation, raw historical persistence, automatic backfill, prior-context response change, SQL schema/timeout change, queue-capacity/full-mode change, A.2.6 implementation, or analytical/reaction definition change was introduced. The live operational path uses a separate 15-minute MarketSituation refresh cadence while normal event/feature/opportunity processing remains on the existing five-second cadence. Normal v1 API routes emit the safe compact shape; the losing universe remains forensic-only.
- **Operational safeguards:** persisted compact AssessmentJson remains limited to 16 KiB; normal current models are limited to 32 KiB; forensic pages default/max at 64 members and 64 KiB. The existing 5,000-event bounded channel and `Wait` full mode are unchanged. Launcher success now requires exit code plus terminal, shutdown, duration, completed-drain, artifact, and validation-success evidence.
- Durable decision: [ADR-013](./docs/adr/ADR-013-versioned-hybrid-market-situation-evidence.md). Detailed chronology: [Batch 2](./docs/archive/VALIDATION_HISTORY.md#marketsituation-provenance--persistence-correction-batch-2-2026-11-27) and [Batch 1](./docs/archive/VALIDATION_HISTORY.md#marketsituation-provenance--persistence-correction-batch-1-2026-11-27).

## All-Symbol Live Throughput Hardening

- **Status:** COMPLETE for bounded/delayed live mode.
- **Observed failure:** A configured-universe AAPL/MSFT/SPY/NOK/GOOGL/AMZN/TSLA/YM run produced **10,251** canonical events but terminated after **148.777 seconds** with `OutOfMemoryException` before its first successful persistence batch. Four concurrent historical SIP retrievals completed with **548,144**, **671,454**, **676,558**, and **725,105** records, confirming multi-session raw-history materialization as the principal memory pressure.
- **Second-run evidence:** The first safeguards removed the OOM and the SQL identity-query timeout, but six initial MarketSituation writes of approximately 50-97 seconds each filled the 5,000-event channel and timed out shutdown.
- **Safeguards:** default prior-session warm-up concurrency is now **2**; `EfScannerStore` uses an indexed event-time range with no-tracking reads instead of a large `Contains` set or the complete symbol/session; its long-lived EF change tracker is cleared after every successful save; and complete MarketSituation evidence is dispatched through a bounded single-worker queue with independent EF scopes and a 300-second graceful-drain budget. Candidate-member batches remain 1,000.
- **Final live validation:** The configured-universe run observed **608.328 seconds** and produced/accepted/dequeued/analyzed/acknowledged **55,137 / 55,137 / 55,137 / 55,137 / 55,137** events across **245** persistence batches. It recorded 0 processing/persistence failures, 0 duplicates, and 0 remaining work; drain completed; terminal validation and launcher both succeeded. The channel reached **5,000**, with **5** waits, **284.604 seconds** total writer wait, and **209.632 seconds** maximum queue age before recovery. Seven MarketSituation writes persisted **539,826 members**, with **91.594 seconds** maximum write latency and no failed writes. Full offline units pass **563/563**, and guarded scanner SQL persistence passes **9/9**.

## A.1 Live Scanner Validation

- **Status:** COMPLETE.
- **Capability validated:** Bounded live Alpaca IEX ingestion through canonicalization, event-time analysis, persistence, live UI observation, deterministic data flow, and graceful shutdown.
- **Final evidence:** The self-describing 30-minute run completed normally with exit code 0, processed 209,616 canonical events and 2,433 snapshots/evaluations, acknowledged all accepted events, drained with zero remaining work, and produced no application Error/Critical log entries. SQL rows matched the exact session. A later same-page 65-second browser observation plus extended monitoring showed continuing Live health and changing market values with no reconnect/error UI or navigation during the run; post-shutdown disconnect behavior was correctly identified as shutdown-related.
- **Important limitation:** Alpaca IEX was limited coverage, one provider run is not exchange-wide proof, unresolved gap reconciliation/backfill was not implemented, and the retained clock evidence did not establish an authoritative provider-to-application UTC bound.
- [Detailed archived evidence](./docs/archive/VALIDATION_HISTORY.md#consolidated-a1-validation-record-2026-10-29) and [same-page closeout](./docs/archive/VALIDATION_HISTORY.md#final-same-page-browser-observation-2026-10-30).

## A.2.1 Market Structure Foundation

- **Status:** COMPLETE.
- **Capability validated:** Scanner-owned provider-neutral universe and confirmed trade-point swing/market-structure features using eligible event-time observations only.
- **Final evidence:** Focused structure tests **13/13**, complete offline units **262/262**, hosted fixture/API/dashboard **2/2**, offline launcher **17/17**, and build **0 warnings/errors**. Replay and provider-option coverage passed **169/169**.
- **Important limitation:** No SQL schema change was required; SQL and live-provider validation were not run at this checkpoint. Structure is descriptive and incomplete retained data yields insufficient structure.
- [Detailed archived evidence](./docs/archive/VALIDATION_HISTORY.md#milestone-a21---provider-neutral-universe-and-market-structure-2026-10-30).

## A.2.2 Trade Plan Foundation

- **Status:** COMPLETE.
- **Capability validated:** Immutable deterministic `trade-plan-v1` geometry, SQL persistence, replay idempotency, collision rejection, API exposure, and Blazor presentation.
- **Final evidence:** Final SQL persistence/migrations **6/6**, same guarded database hosted fixture test **1/1 twice without reset**, full integrations **13/13**, offline units **279/279**, and build **0 warnings/errors**. Clean and legacy schema paths, decimal geometry, full round-trip fields, and immutable replay were verified.
- **Important limitation:** Reward/risk remains descriptive geometry; no minimum veto, execution readiness, position state, or trade instruction was introduced.
- [Detailed archived evidence](./docs/archive/VALIDATION_HISTORY.md#final-a22-six-stage-sql-validation-2026-10-30).

## A.2.3a Prior-Session Market Context

- **Status:** COMPLETE.
- **Capability validated:** Separate versioned `prior-session-context-v1`, explicit fixture calendar/session provenance, prior-session-only pivot confirmation, honest partial/unavailable completeness, and all eligible confirmed candidate selection.
- **Final evidence:** Corrected focused prior-context tests **11/11**, full offline units **290/290**, hosted fixture/API/dashboard **2/2**, and build **0 warnings/errors**. The correction proved nearest support/resistance selection uses all confirmed pivots rather than truncating to latest/previous.
- **Important limitation:** Fixture coverage remained partial and could not establish complete official high/low/close; A.2.3a introduced no live historical source or SQL persistence.
- [Detailed archived evidence](./docs/archive/VALIDATION_HISTORY.md#milestone-a23a-correction---prior-context-candidate-truncation-2026-10-31).

## A.2.3b Tracked Opportunity + Pre-Trade Readiness

- **Status:** COMPLETE.
- **Capability validated:** One immutable tracked `PlanId` per symbol/session, controlled lifecycle, restart restoration, and versioned `pre-trade-readiness-v2` assessment/history without moving pinned geometry.
- **Final evidence:** Initial guarded SQL persistence/migrations **9/9**, focused tracked/readiness/restart **3/3**, same-database hosted fixture **1/1 twice**, and full integrations **16/16**. PR #2 final guarded revalidation passed tracked/readiness SQL **3/3**, persistence **7/7**, migration **2/2**, hosted fixture **1/1 twice**, full integrations **16/16**, units **361/361**, and build **0 warnings/errors**.
- **Important limitation:** Readiness describes current market conditions only, reports `CurrentSessionOnly`, and is not an execution instruction. The application does not know holdings, and position/account management is not implemented.
- [Detailed archived evidence](./docs/archive/VALIDATION_HISTORY.md#milestone-a23b---sql-validation-closeout-2026-11-01) and [PR #2 correction revalidation](./docs/archive/VALIDATION_HISTORY.md#pr-2---guarded-sql-correction-revalidation-2026-11-05).

## A.2.4a Structural Level Interaction

- **Status:** COMPLETE.
- **Capability validated:** `market-situation-v1` independently describes approaching, testing, and crossed support/resistance, including simultaneous sides, deterministic provenance, API/UI projection, and immutable SQL history.
- **Final evidence:** Evaluator **18/18**, expanded hosted API/dashboard **3/3**, SQL persistence/migrations **10/10**, same-database hosted SQL **1/1 twice**, full offline units **379/379**, and build **0 warnings/errors**. The guarded full integration run passed **17/17** before a supplemental hosted-only test; that added hosted suite passed **3/3**.
- **Important limitation:** Thresholds are provisional and not market calibrated. MarketSituation is descriptive and does not establish a hold, rejection, breakdown, breakout, failed breakout, or any setup/readiness change.
- [Detailed archived evidence](./docs/archive/VALIDATION_HISTORY.md#a24a---structural-level-interaction-2026-11-05).

## A.2.4b Structural Level Reaction Classification

- **Status:** COMPLETE.
- **Capability validated:** Event-time `market-reaction-v1` episodes for the six approved structural reactions, pinned interaction geometry, conservative `ContinuityUnknown` restart handling, immutable assessments, non-gating research context, SQL persistence, API, and Blazor projection.
- **Final evidence:** Evaluator **16/16**, persistence/continuity/research SQL **10/10 twice**, tracker **3/3**, hosted structure/reaction **7/7**, SQL persistence **8/8**, migrations **2/2**, same-database hosted fixture **1/1 twice**, full guarded integrations **40/40**, units **398/398**, and build **0 warnings/errors**.
- **Important limitation:** Reactions remain descriptive/non-gating, are not setup detectors or trading instructions, use provisional uncalibrated thresholds, and do not imply outcome, probability, or profitability.
- [Detailed archived evidence](./docs/archive/VALIDATION_HISTORY.md#a24b-final-closeout-2026-11-10).

## A.2.5 Live Prior-Session Historical Context

- **Status:** COMPLETE; Batches 1-4 COMPLETE.
- **Capability validated:** Provider-independent calendar/history contracts, bounded Alpaca historical SIP pagination and normalization, strict completeness/provenance reconstruction, terminal-before-first-analysis warm-up, single-flight scope coordination, `CurrentSessionOnly` fallback, and frozen MarketSituation/MarketReaction provenance integration without changing swing/setup/plan/readiness behavior.
- **Final regression evidence:** Calendar/history **12/12**, reconstruction **22/22**, existing prior-context **11/11**, warm-up/single-flight **13/13**, MarketSituation **18/18**, MarketReaction **19/19**, readiness **71/71**, pipeline/publication **31/31**, TradePlan/Momentum **39/39**, fixture/replay **149/149**, full units **452/452**, hosted non-SQL integration **31/31**, launcher interception **18/18**, and build **0 warnings/errors**. SQL was not required because no SQL model, migration, store, or persistence behavior changed.
- **Provider/live evidence:** Bounded AAPL validation used provider **Alpaca**, historical feed **SIP**, and source **Historical REST**. The production calendar resolved the 2026-11-24 regular session `14:30Z`-`21:00Z`; pagination exhausted normally at **73 pages / 722,167 normalized records**, with **0 duplicates**, exact inclusive coverage, no known gaps, and final `CompleteUsable` / `Available`. Reconstructed high/low were **359.9797 / 303.42**, and the last eligible regular-session trade was **354.238** at **20:59:59.9936641Z** under last-eligible-trade semantics, not an official-close claim.
- **Retention/provenance evidence:** Raw historical trades were neither persisted nor exposed. SIP historical provenance remained distinct from configured live IEX provenance.
- **Important limitation:** The 120-second hosted IEX AAPL run authenticated after hours and received no market events, so naturally occurring regular-session warm-up, live `PriorSessionEnhanced` MarketSituation participation, and prior-level MarketReaction participation were not observed and were not claimed. Historical-source candidate counts, where needed for provenance, are trade-point micro-pivot candidates and are not ranked structural zones.
- [Detailed archived final closeout](./docs/archive/VALIDATION_HISTORY.md#a25-final-closeout-2026-11-26).

## A.2.6 Structural Significance + Multi-Session Trend Context

- **Status:** Batch 1 COMPLETE; Batch 2 COMPLETE offline (compact/equivalence closeout); overall A.2.6 IN PROGRESS / PRODUCTION PAUSED.
- **Capability validated:** Exact three-session calendar/historical reconstruction, one-raw-session-at-a-time processing, explicit completeness/provenance failure, complete-link recurring zones, exact extrema/trend, and an analytically equivalent compact-all-pivots representation. Shared session identity and interned version references remove repetition; all scalar evidence remains bounded by the existing per-session input limit.
- **Final offline evidence:** Focused A.2.6 tests passed **87/87** and full offline units **557/557**. Full-pivot oracle and compact path matched material assessments, including exact bounds, representative identities, omitted counts, evidence-known times, trend, `ZoneId`, `AssessmentId`, unavailable identity, deterministic reorder, and replay. Seeded property coverage, unsafe local-discard/local-representative counterexamples, cancellation, a **100,000-pivot** session, and **6,000 pivots across three sessions** passed.
- **Feasibility conclusion:** Exact small bounded-count per-session reduction is **not possible under `multi-session-structure-v1`**: any qualifying pivot can affect cross-session recurrence, complete-link membership, zone geometry, counts, and deterministic identity. The selected category-B compact representation retains every pivot scalar up to the existing operational cap.
- **Resource/boundary evidence:** Peak raw historical sessions retained is **1**; diagnostics distinguish per-session input counts, pivots, compact bytes, retained/peak pivot representations, and global clustering working-set count. Raw historical events and pivots are not persisted. No provider, SQL/schema, production pipeline/ScannerState, MarketSituation/MarketReaction, setup/TradePlan/readiness, API, or Blazor behavior changed.
- **Important limitation:** A.2.6 production Batch 3 is NOT STARTED and requires separate owner authorization. The offline compact representation does not claim a small fixed pivot-count bound.
- [Detailed compact/equivalence closeout](./docs/archive/VALIDATION_HISTORY.md#a26-batch-2-compact-all-pivots-equivalence-closeout-2026-11-28).
