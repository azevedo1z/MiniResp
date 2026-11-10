#!/usr/bin/env bash
# Usage:  HOST=http://localhost:8080 CAPACITY=50 REQUESTS=500 CONCURRENCY=50 ./load-test.sh
set -euo pipefail

GREEN='\033[0;32m'
CYAN='\033[0;36m'
YELLOW='\033[1;33m'
RED='\033[0;31m'
NC='\033[0m'

pause_if_double_clicked() {
  if [[ "${SHLVL:-1}" -le 1 && "${TERM_PROGRAM:-}" == "mintty" ]]; then
    read -rp $'\nPress Enter to close...' || true
  fi
}

report=""
trap 'rm -f "$report"; pause_if_double_clicked' EXIT

echo -e "${CYAN}======================================================${NC}"
echo -e "${CYAN}      Reservation Load Test Execution                 ${NC}"
echo -e "${CYAN}======================================================${NC}\n"

HOST="${HOST:-http://localhost:8080}"
CAPACITY="${CAPACITY:-50}"
REQUESTS="${REQUESTS:-500}"
CONCURRENCY="${CONCURRENCY:-50}"
NETWORK="${NETWORK:-rushhour_default}"
TARGET="${TARGET:-http://lb}"
OHA_IMAGE="ghcr.io/hatoo/oha:latest"

echo -e "${YELLOW}[INFO] Test Configuration:${NC}"
echo -e "   - Host:        ${HOST}"
echo -e "   - Target:      ${TARGET} (network ${NETWORK})"
echo -e "   - Capacity:    ${CAPACITY}"
echo -e "   - Requests:    ${REQUESTS}"
echo -e "   - Concurrency: ${CONCURRENCY}\n"

if ! command -v docker &> /dev/null; then
  echo -e "${RED}[ERROR] Docker not found. The load is fired from a container.${NC}" >&2
  exit 1
fi

echo -e "${YELLOW}[1/3] Creating test event on the server...${NC}"

event_id=$(curl -s -X POST "$HOST/events" \
  -H 'Content-Type: application/json' \
  -d "{\"name\":\"Load Test\",\"capacity\":$CAPACITY}" \
  | sed -n 's/.*"id":"\([^"]*\)".*/\1/p' | tr -d '\r\n')

if [ -z "$event_id" ]; then
  echo -e "${RED}[ERROR] Failed to create event at ${HOST}. Ensure the API is running and the POST endpoint is implemented.${NC}" >&2
  exit 1
fi

echo -e "${GREEN}[OK] Event created successfully. ID: ${event_id}${NC}\n"

echo -e "${YELLOW}[2/3] Firing ${REQUESTS} reservations (Concurrency: ${CONCURRENCY})...${NC}"

docker image inspect "$OHA_IMAGE" &> /dev/null || docker pull -q "$OHA_IMAGE" > /dev/null

report=$(mktemp)
SECONDS=0
MSYS_NO_PATHCONV=1 docker run --rm --network "$NETWORK" "$OHA_IMAGE" \
  -n "$REQUESTS" -c "$CONCURRENCY" -m POST \
  -H 'Content-Type: application/json' -d '{"quantity":1}' \
  --no-tui "$TARGET/events/$event_id/reservations" > "$report" 2>&1 &
fire_pid=$!

reserved=0
while kill -0 "$fire_pid" 2>/dev/null; do
  available=$(curl -s "$HOST/events/$event_id" | sed -n 's/.*"available":\([0-9]*\).*/\1/p' || true)
  if [[ -n "$available" ]]; then
    reserved=$((CAPACITY - available))
  fi
  printf '\r      Elapsed: %ds | Reserved so far: %d' "$SECONDS" "$reserved"
  sleep 1
done

if ! wait "$fire_pid"; then
  echo -e "\n${RED}[ERROR] Load generator failed:${NC}" >&2
  cat "$report" >&2
  exit 1
fi

echo -e "\n\n${CYAN}[INFO] Results:${NC}"

awk -v green="$GREEN" -v red="$RED" -v nc="$NC" '
  /^ *Total:/        { total = sprintf("%.2f %s", $2, $3) }
  /Requests\/sec:/   { rps = sprintf("%.0f", $2) }
  /^ *50\.00% in/    { p50 = sprintf("%.2f %s", $3, $4) }
  /^ *95\.00% in/    { p95 = sprintf("%.2f %s", $3, $4) }
  /^ *99\.00% in/    { p99 = sprintf("%.2f %s", $3, $4) }
  /^[A-Za-z]/        { section = "" }
  /^Status code distribution:/ { section = "status"; next }
  /^Error distribution:/       { section = "error"; next }
  section == "status" && /\[[0-9]+\]/ {
    code = substr($1, 2, length($1) - 2)
    color = (code ~ /^2/) ? green : red
    statuses = statuses sprintf("   %sStatus %s:%s     %s\n", color, code, nc, $2)
  }
  section == "error" && /\[[0-9]+\]/ {
    count = substr($1, 2, length($1) - 2); $1 = ""
    errors = errors sprintf("   %sNo response:%s   %s (%s)\n", red, nc, count, substr($0, 2))
  }
  END {
    printf "   Throughput:     %s req/s (total: %s)\n", rps, total
    printf "   Latency p50:    %s\n", p50
    printf "   Latency p95:    %s\n", p95
    printf "   Latency p99:    %s\n", p99
    printf "%s%s", statuses, errors
  }' "$report"

if [[ "${FULL_REPORT:-0}" == "1" ]]; then
  echo -e "\n${CYAN}[INFO] Full load generator report:${NC}"
  cat "$report"
fi
echo ""

echo -e "${YELLOW}[3/3] Fetching final event state...${NC}"
FINAL_STATE=$(curl -s "$HOST/events/$event_id")

echo -e "\n${CYAN}[INFO] Final State:${NC}"

if command -v jq &> /dev/null; then
    echo "$FINAL_STATE" | jq .
else
    echo "$FINAL_STATE"
fi

echo -e "\n${GREEN}[OK] Load test completed.${NC}"
