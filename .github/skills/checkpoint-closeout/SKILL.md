---
name: checkpoint-closeout
description: Close out an approved MarketOpportunityEngine implementation batch or checkpoint with focused validation, evidence, documentation reconciliation, and an explicit COMPLETE, PARTIAL, or BLOCKED result.
---

# Checkpoint closeout

Use this skill only when the user explicitly asks to close, validate, reconcile, or declare completion of an approved batch/checkpoint. Do not turn roadmap entries into implementation authorization.

## Establish the approval boundary

1. Read `.github/copilot-instructions.md`, `PROJECT_STATUS.md`, `PRODUCT_ROADMAP.md`, and `README.md`.
2. Read the current implementation, tests, and relevant ADRs. Read `VALIDATION_SUMMARY.md` when closeout evidence is involved.
3. State whether the request covers an internal batch or the overall checkpoint. Do not mark an internal batch as complete if work assigned to that batch is unfinished, and do not mark the overall checkpoint complete when later batches remain.
4. Treat `PROJECT_STATUS.md` claims as hypotheses. Implementation and passing validation are required evidence.

## Validate without changing scope

- Run the smallest focused offline tests first, then the build.
- Run SQL/integration validation when the change affects SQL behavior. Verify and independently guard the dedicated test database first; never redirect tests toward development or live-validation databases.
- Run hosted-app verification when the change affects end-to-end behavior.
- Run live-provider validation only when the approved batch explicitly requires it and the user has authorized the provider run.
- Preserve configured provider, feed, timeout, queue, concurrency, analytical, and definition-version settings unless the approved task explicitly includes changing one.
- Do not expose credentials, tokens, connection strings, or raw sensitive diagnostics.
- Preserve first-failure and abnormal-exit semantics. A source change alone is not validation evidence.

## Reconcile current documents

For a successful batch or checkpoint closeout:

1. Update `PROJECT_STATUS.md` with the exact overall and batch state and the immediate next authorized task.
2. Update `README.md` if current capabilities or limitations changed.
3. Update `PRODUCT_ROADMAP.md` and the relevant ADR when an approved architectural contract changed.
4. Record concise milestone evidence in `VALIDATION_SUMMARY.md`; retain detailed chronology in `docs/archive/VALIDATION_HISTORY.md` only when useful.
5. Search current documents for contradictory claims. Do not rewrite historical validation merely to make it match the present.

Stop and report a contradiction if implementation, tests, architecture, or approval scope cannot be reconciled without changing an approved decision.

## Completion result

Return exactly one classification:

- **COMPLETE**: all requirements and required validation pass, and every directly affected current document agrees.
- **PARTIAL**: approved work exists but required validation or documentation reconciliation is incomplete.
- **BLOCKED**: an external prerequisite, missing authorization, failed guard, or unresolved architectural conflict prevents completion.

Include the focused commands run, their outcomes, affected files, and the single remaining next action for PARTIAL or BLOCKED. Do not claim completion from code presence, an individual test, or a stale status statement.
