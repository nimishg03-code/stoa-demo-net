# Stoa — Event-Sourced Payments API

A minimal, production-oriented payments service in **.NET 11 / ASP.NET Core Minimal APIs** backed by SQLite, demonstrating:

- **DDD:** Validated, immutable `Money` value object (`decimal` + 3-letter ISO currency) and encapsulated `Payment` aggregate with `Decide` / `Apply` separation.
- **Explicit State Machine:** Single transition lookup table (`PaymentStateMachine`) governing `Created → Authorized → Captured` and `Created | Authorized → Failed`.
- **Event Sourcing:** Append-only `payment_events` table with `PRIMARY KEY (aggregate_id, version)` optimistic concurrency and `BEGIN IMMEDIATE` (`deferred: false`) transactions.
- **CQRS:** Write-side commands append domain events; read-side queries (`GET /payments`, `GET /payments/{id}`) read from a synchronously projected `payment_read_model` table, while `GET /payments/{id}/events` exposes the raw audit stream.
- **Saga Orchestration & Compensation:** `PaymentSettlementSaga` coordinates internal authorization (`Authorize`), an external banking rail call (`IBankingRailClient`) outside any DB lock, and automatic compensation (`Fail`) on provider failure.

---

## Architecture

```mermaid
flowchart TB
    Client["HTTP Client"] --> EP["PaymentEndpoints (Minimal API)"]

    EP -->|"Commands (POST)"| IP["IPaymentStore (EventSourcedPaymentStore)"]
    EP -->|"Settle (POST /settle)"| SAGA["PaymentSettlementSaga"]
    EP -->|"Queries (GET)"| PRS["PaymentReadStore"]
    EP -->|"Audit Stream (GET /events)"| SES["SqliteEventStore"]

    SAGA -->|"Step 1 & 2"| IP
    SAGA -->|"External Call (No DB Lock)"| RAIL["MockBankingRailClient"]

    IP --> PAY["Payment Aggregate + Money + PaymentStateMachine"]
    IP --> SES
    IP -->|"Same-Tx Projection"| PRS

    SES --> T1[("payment_events")]
    IP --> T2[("idempotency_keys")]
    PRS --> T3[("payment_read_model")]
```

---

## Quick Start

### Run the Test Suite (39 Tests)
```bash
dotnet test Stoa.sln --tl:off
```

### Run the API Locally
```bash
dotnet run --project src/Stoa.Api
# Listening on http://localhost:5000
```

---

## Demo Walkthrough (`curl`)

### 1. Create & Idempotent Replay
```bash
# Create payment (201 Created)
curl -i -X POST http://localhost:5000/payments \
  -H "Content-Type: application/json" \
  -H "Idempotency-Key: demo-1" \
  -d '{"amount": 100.50, "currency": "usd"}'

# Replay same key + same body (200 OK, returns original payment)
curl -i -X POST http://localhost:5000/payments \
  -H "Content-Type: application/json" \
  -H "Idempotency-Key: demo-1" \
  -d '{"amount": 100.50, "currency": "USD"}'

# Reuse same key with different body (422 Unprocessable Entity)
curl -i -X POST http://localhost:5000/payments \
  -H "Content-Type: application/json" \
  -H "Idempotency-Key: demo-1" \
  -d '{"amount": 250.00, "currency": "USD"}'
```

### 2. Happy-Path Saga Settlement (`Created → Authorized → Captured`)
```bash
ID=$(curl -s -X POST http://localhost:5000/payments \
  -H "Content-Type: application/json" \
  -H "Idempotency-Key: settle-ok-1" \
  -d '{"amount": 75.00, "currency": "USD"}' | python3 -c "import sys,json; print(json.load(sys.stdin)['id'])")

curl -i -X POST http://localhost:5000/payments/$ID/settle
curl -s http://localhost:5000/payments/$ID/events
```

### 3. Failure-Path Saga Compensation (`Created → Authorized → Failed`)
```bash
FAIL_ID=$(curl -s -X POST http://localhost:5000/payments \
  -H "Content-Type: application/json" \
  -H "Idempotency-Key: settle-fail-1" \
  -d '{"amount": 75.00, "currency": "USD"}' | python3 -c "import sys,json; print(json.load(sys.stdin)['id'])")

curl -i -X POST http://localhost:5000/payments/$FAIL_ID/settle \
  -H "X-Simulate-Failure: true"
curl -s http://localhost:5000/payments/$FAIL_ID/events
```

---

## Documentation
- [DECISIONS.md](DECISIONS.md) — Architecture Decision Records & trade-offs
- [AGENT_RULES.md](AGENT_RULES.md) — Engineering & AI-assisted development guardrails
