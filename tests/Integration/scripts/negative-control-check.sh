#!/usr/bin/env bash
set -euo pipefail

MICROSERVICES_DIR="${MICROSERVICES_REPO_PATH:-../quickapp-microservices}"
CONTROLLER_FILE="${MICROSERVICES_DIR}/src/Services/Order/Order.API/Controllers/OrderController.cs"

if [[ ! -f "${CONTROLLER_FILE}" ]]; then
  echo "ERROR: OrderController.cs not found at ${CONTROLLER_FILE}" >&2
  exit 1
fi

restore() {
  sed -i 's/\[Route("orders-broken")\]/[Route("orders")]/' "${CONTROLLER_FILE}"
  docker compose -f docker-compose.test.yml up -d --build order-service >/dev/null
}
trap restore EXIT

echo "1. Breaking OrderController route to [Route(\"orders-broken\")]..."
sed -i 's/\[Route("orders")\]/[Route("orders-broken")]/' "${CONTROLLER_FILE}"
docker compose -f docker-compose.test.yml up -d --build order-service >/dev/null

echo "2. Running contract + coverage meta-tests against the broken wire..."
if dotnet test tests/Integration --filter "FullyQualifiedName~GetOrderById_SeededOrder|FullyQualifiedName~AllOrderServiceOpenApiRoutes"; then
  echo "ERROR: Negative control FAILED — tests passed despite broken contract!" >&2
  exit 1
fi

echo "Negative control PASSED — breaking the contract caused wire tests and OpenAPI meta-test to fail."
