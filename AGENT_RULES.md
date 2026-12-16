# Agent Coding Rules & Guardrails

Guardrails enforced for AI-assisted changes in `Stoa`.

## Domain & Financial Safety
- **Never use `float` or `double` for money.** Always use `decimal` wrapped in the validated `Money` value object (`Amount > 0`, 3-letter uppercase ISO currency).
- **Single transition table.** Every payment state change must go through `PaymentStateMachine.TryTransition`; do not scatter `if/else` state checks across handlers or stores.
- **Strict aggregate encapsulation.** `Payment.Apply` stays `private`; state is only rebuilt by folding committed events via `Payment.Rehydrate`.

## Persistence & Concurrency
- **Append-only event log.** Never `UPDATE` or `DELETE` rows in `payment_events` (or future ledger tables).
- **Parameterized SQL only.** Always bind `@parameters` via `cmd.Parameters.AddWithValue`; never interpolate variables into SQL strings.
- **Explicit write-lock semantics.** Use `connection.BeginTransaction(deferred: false)` (`BEGIN IMMEDIATE`) in SQLite for atomic read-check-write transactions; in PostgreSQL, use `READ COMMITTED` with `UNIQUE` constraints / `ON CONFLICT DO NOTHING`.
- **No external I/O inside DB transactions.** External provider calls (e.g., `IBankingRailClient`) must run outside open database transactions; handle failures via Saga compensation.

## Verification & Hygiene
- **Test gates.** Every new command/endpoint requires xUnit tests covering the happy path, idempotency or invalid-input failure, and concurrency or compensation behavior.
- **Isolated tests.** Integration test classes must use `TestApiFactory` (unique temp SQLite DB deleted in `Dispose()`), never a shared `stoa.db`.
- **No committed artifacts.** Keep `bin/`, `obj/`, `.nuget/`, `.local/`, `Library/`, and `*.db*` in `.gitignore`.
- **Small, reviewable diffs.** Prefer KISS/DRY and explain trade-offs in `DECISIONS.md` before adding abstractions.


## Engineering Principles (KISS & DRY)
- **KISS (Keep It Simple):** No MediatR, ORMs, or premature snapshots—plain Minimal APIs, direct `Microsoft.Data.Sqlite` queries, synchronous CQRS projection in the same transaction, and a 2-step Saga.
- **Single sources of truth (DRY):**
  - `PaymentStateMachine.AllowedTransitions` — one table defines all valid transitions (no scattered `if/else` state checks).
  - `PaymentEventSerializer.EventTypes` — one type registry handles all event serialization/deserialization.
  - `Money.Create` — one validation entry point shared by the API boundary and persistence layer.
  - Shared helpers (`PaymentReadStore.ReadRow`, `TestApiFactory`) eliminate duplicated row-mapping and test-server setup.
