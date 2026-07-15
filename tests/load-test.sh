#!/usr/bin/env bash
# Usage:  HOST=http://localhost:8080 CAPACITY=50 REQUESTS=500 CONCURRENCY=50 ./load-test.sh
set -euo pipefail

GREEN='\033[0;32m'
CYAN='\033[0;36m'
YELLOW='\033[1;33m'
RED='\033[0;31m'
NC='\033[0m'

echo -e "${CYAN}======================================================${NC}"
echo -e "${CYAN}      Reservation Load Test Execution                 ${NC}"
echo -e "${CYAN}======================================================${NC}\n"

HOST="${HOST:-http://localhost:8080}"
CAPACITY="${CAPACITY:-50}"
REQUESTS="${REQUESTS:-500}"
CONCURRENCY="${CONCURRENCY:-50}"

echo -e "${YELLOW}[INFO] Test Configuration:${NC}"
echo -e "   - Host:        ${HOST}"
echo -e "   - Capacity:    ${CAPACITY}"
echo -e "   - Requests:    ${REQUESTS}"
echo -e "   - Concurrency: ${CONCURRENCY}\n"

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

echo -e "${YELLOW}[2/3] Firing ${REQUESTS} concurrent reservations (Concurrency: ${CONCURRENCY})...${NC}"
echo -e "      Please wait, this may take a few seconds...\n"

echo -e "${CYAN}[INFO] HTTP Status Code Counts:${NC}"

seq "$REQUESTS" | xargs -P "$CONCURRENCY" -I {} \
  curl -s -o /dev/null -w "%{http_code}\n" -X POST \
    "$HOST/events/$event_id/reservations" \
    -H 'Content-Type: application/json' \
    -d '{"quantity":1}' \
  | tr -d '\r' \
  | sort | uniq -c | while read -r count status; do
      if [[ "$status" == 2* ]]; then
          echo -e "   ${GREEN}✔ Status ${status}:${NC} ${count} requests"
      elif [[ -z "$status" || "$status" == "000" || "$status" == "0" ]]; then
          echo -e "   ${RED}✖ Connection Failed / No Response:${NC} ${count} requests"
      else
          echo -e "   ${RED}✖ Status ${status}:${NC} ${count} requests"
      fi
  done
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