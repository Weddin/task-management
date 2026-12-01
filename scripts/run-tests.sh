#!/usr/bin/env bash
#
# Runs the whole test pyramid of the task management solution against the isolated
# infrastructure of docker-compose.test.yml.
#
#   ./scripts/run-tests.sh              build + unit tests + integration tests
#   ./scripts/run-tests.sh unit         build + unit tests only
#   ./scripts/run-tests.sh integration  build + integration tests only
#
# The integration suite also starts the test containers by itself, but starting them here first
# keeps container start-up out of the test timeout and makes the failure messages easier to read.
# The development containers of docker-compose.yml are never touched by this script.
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
configuration="${CONFIGURATION:-Release}"
scope="${1:-all}"

cd "$repository_root"

start_test_infrastructure() {
    echo "==> Starting test infrastructure (docker compose -f docker-compose.test.yml up -d --wait)"
    docker compose -f docker-compose.test.yml up -d --wait
}

build() {
    echo "==> Building TaskManagement.sln (-c $configuration)"
    dotnet build TaskManagement.sln -c "$configuration"
}

run_unit_tests() {
    echo "==> Unit tests"
    dotnet test tests/TaskManagement.UnitTests -c "$configuration"
}

run_integration_tests() {
    echo "==> Integration tests (real PostgreSQL on 5434, real RabbitMQ on 5673)"
    dotnet test tests/TaskManagement.IntegrationTests -c "$configuration"
}

case "$scope" in
    all)
        start_test_infrastructure
        build
        run_unit_tests
        run_integration_tests
        ;;
    unit)
        build
        run_unit_tests
        ;;
    integration)
        start_test_infrastructure
        build
        run_integration_tests
        ;;
    *)
        echo "usage: $0 [all|unit|integration]" >&2
        exit 2
        ;;
esac

echo "==> Done"
