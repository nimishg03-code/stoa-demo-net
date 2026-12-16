# Architecture & Design Decisions

> Drafted for interview defense. Edit or expand any entry as you refine the system.

## 1. `Money` as a Validated `sealed record` Value Object
- **Chose:** Immutable `sealed record Money(decimal Amount, string Currency)` that validates `Amount > 0` and normalizes `Currency` to a 3-letter uppercase ISO code on creation.
- **Alternative:** Passing raw `decimal amount` and `string currency` across domain and store methods.
- **Trade-off:** Eliminates primitive obsession and gives free value-based equality (`==`) for idempotency checks, at the cost of a small mapping step at the API boundary.

## 2. `Decide` / `Apply` Separation on `Payment` Aggregate
- **Chose:** Pure `Decide` methods validate commands against `PaymentStateMachine` and return new domain events; `Apply` folds historical events into state without validation.
- **Alternative:** Mutating `State` directly inside command methods and emitting events as a side effect.
- **Trade-off:** Enables deterministic, side-effect-free unit tests (`given events -> when command -> then events`), at the cost of slightly more boilerplate than a CRUD entity.

## 3. Optimistic Concurrency via `PRIMARY KEY (aggregate_id, version)`
- **Chose:** Expected-version check enforced by the database primary key on `(aggregate_id, version)` in `payment_events`.
- **Alternative:** Pessimistic row locks (`SELECT ... FOR UPDATE`) or an application-level `Lock`.
- **Trade-off:** Scales across multiple API instances without holding locks, at the cost of clients/callers needing to handle `409 Conflict` when two writers race on the same aggregate.

## 4. Co-located `idempotency_keys` Table in the Same Transaction
- **Chose:** Store `idempotency_keys` in SQLite and insert into it inside the same transaction as `PaymentCreated` (`version = 1`).
- **Alternative:** Scanning/indexing `payment_events` payloads by `idempotency_key`.
- **Trade-off:** Preserves `O(1)` key lookup and `422` body-mismatch detection without scanning event JSON, while keeping `CreateOrGet` atomic.

## 5. Full Event Fold Without Snapshots
- **Chose:** Rehydrate `Payment` by folding all events from `version = 1`.
- **Alternative:** Periodic state snapshots every N events.
- **Trade-off:** Simple (KISS) and bug-free because payment streams are tiny (2–4 events); snapshots can be added later if aggregate streams ever grow long.


## 6. Synchronous CQRS Read-Model Projection
- **Chose:** Update `payment_read_model` inside the same SQLite transaction that appends to `payment_events` (`ON CONFLICT(payment_id) DO UPDATE`).
- **Alternative:** Asynchronous projection via a background worker / outbox / message broker.
- **Trade-off:** Guarantees strong immediate consistency (`GET /payments/{id}` reflects writes instantly) and keeps the architecture simple for a single-node service; at higher write scale, async projections decouple write latency from read updates at the cost of eventual consistency.

## 7. 2-Step Settlement Saga With Explicit Compensation
- **Chose:** `PaymentSettlementSaga` performs Step 1 (`Authorize` in DB), calls `IBankingRailClient` **outside** any DB transaction, then executes Step 2 (`Capture`) or compensates (`Fail`).
- **Alternative:** Holding a database transaction open across the external HTTP call, or distributed 2-phase commit (2PC).
- **Trade-off:** Avoids holding DB locks during slow/flaky network calls and keeps failure recovery explicit and auditable (`PaymentCreated → PaymentAuthorized → PaymentFailed`), at the cost of transient intermediate states (`Authorized`) and needing idempotent compensation.

## 8. SQLite `BEGIN IMMEDIATE` vs. PostgreSQL `ON CONFLICT`
- **Chose:** `connection.BeginTransaction(deferred: false)` (`BEGIN IMMEDIATE`) in `Microsoft.Data.Sqlite` so concurrent writers serialize cleanly on `busy_timeout = 5000` instead of failing on deferred read→write lock upgrades.
- **Alternative:** `IsolationLevel.Serializable` (which still issues `BEGIN DEFERRED` in `Microsoft.Data.Sqlite`).
- **Trade-off:** Eliminates race-condition `500` errors on single-file SQLite; in production PostgreSQL, we would switch to `READ COMMITTED` with `INSERT ... ON CONFLICT (key) DO NOTHING` (or catch unique-violation `23505`) so requests with *different* keys run in parallel with zero global locking.
