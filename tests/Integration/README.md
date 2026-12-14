# QuickApp Integration Tests

Integration, contract, serialization, and end-to-end tests covering the HTTP integration between `QuickApp.Server` (`OrdersService`) and the companion `Order.API` microservice (`quickapp-microservices`), sharing DTOs from `Shared.Contracts`.

## Prerequisites

- Docker and Docker Compose v2+
- .NET 10 SDK
- Companion `quickapp-microservices` repository cloned beside `quickapp-monolith` (or set `MICROSERVICES_REPO_PATH=/path/to/quickapp-microservices`)

## Running the Suite

```bash
# 1. Start PostgreSQL, order-service, monolith (ASPNETCORE_ENVIRONMENT=Test), and seed-data
docker compose -f docker-compose.test.yml up -d --build

# 2. Run the full integration test suite with XPlat code coverage
dotnet test tests/Integration --collect:"XPlat Code Coverage" --results-directory ./TestResults

# 3. Verify 100% branch coverage on OrdersService error-handling paths
python3 tests/Integration/scripts/check-coverage-gate.py

# 4. Tear down containers and volumes
docker compose -f docker-compose.test.yml down -v
```

### Excluding Integration Tests in Unit Runs

Every test in `QuickApp.IntegrationTests` is tagged with `[Trait("Category", "Integration")]`. Exclude them during unit-only runs:

```bash
dotnet test --filter "Category!=Integration"
```

## Project Layout

- `Fixtures/` — `ComposeStackFixture` (healthcheck wait + DB/log helpers), `RecordingDelegatingHandler`, `StubHttpMessageHandler`
- `Contract/OrderServiceContractTests.cs` — Wire contract tests against `order-service` + `OrdersService` error-handling tests
- `Contract/CoverageMatrixTests.cs` — Executable meta-tests enforcing OpenAPI route coverage, endpoint × outcome matrix, and failure-mode coverage
- `E2E/OrderFlowTests.cs` — Monolith customer creation → order placement → Postgres + `GET /orders/{id}` persistence check → outbound HTTP verification (`order-service` access logs and `RecordingDelegatingHandler`)
- `Serialization/ContractSerializationTests.cs` — Bidirectional JSON roundtrip tests using `OrdersService.JsonOptions` and `OrderServiceJsonOptions`
- `seed-data/` — PostgreSQL database initialization (`quickappdb`, `orderdb`) and idempotent test seed data

## Endpoint × Outcome Coverage Matrix

Enforced mechanically by `Contract/CoverageMatrixTests.cs` via `[Trait("Endpoint", ...)]`, `[Trait("Outcome", ...)]`, and `[Trait("FailureMode", ...)]`:

| Endpoint | Success | 400 | 404 | 500/timeout |
|---|---|---|---|---|
| `POST /orders` | ✓ | ✓ | — | ✓ |
| `GET /orders/{id}` | ✓ | — | ✓ | ✓ |
| `GET /orders` | ✓ | — | — | ✓ |
| `PUT /orders/{id}/status` | ✓ | ✓ | ✓ | ✓ |

Required failure modes (`FailureMode` trait): `Timeout`, `NetworkError`, `MalformedResponse`, `ServerError`.

## Negative-Control Check

To prove tests exercise the real wire rather than a stub, break the contract (rename the `OrderController` route) and confirm both the contract test and OpenAPI meta-test fail:

```bash
bash tests/Integration/scripts/negative-control-check.sh
```
