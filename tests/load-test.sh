#!/usr/bin/env bash
#
# Fires many concurrent reservations at a single event to observe behaviour under
# contention. Counts the HTTP status codes and prints final availability.
#
# Both instances share one PostgreSQL row, and the reserve is an atomic conditional
# UPDATE — so even through the load balancer (:8080) successful reservations never
# exceed capacity. Crank the numbers up and watch latency climb instead: that growing
# contention on the single row is the motivation for the Phase 2 Redis layer.
#
# Usage:  HOST=http://localhost:8080 CAPACITY=50 REQUESTS=500 CONCURRENCY=50 ./load-test.sh
set -euo pipefail

HOST="${HOST:-http://localhost:8080}"
CAPACITY="${CAPACITY:-50}"
REQUESTS="${REQUESTS:-500}"
CONCURRENCY="${CONCURRENCY:-50}"

event_id=$(curl -s -X POST "$HOST/events" \
  -H 'Content-Type: application/json' \
  -d "{\"name\":\"Load Test\",\"capacity\":$CAPACITY}" \
  | sed -n 's/.*"id":"\([^"]*\)".*/\1/p')

if [ -z "$event_id" ]; then
  echo "Failed to create event at $HOST" >&2
  exit 1
fi

echo "host=$HOST event=$event_id capacity=$CAPACITY requests=$REQUESTS concurrency=$CONCURRENCY"
echo "HTTP status code counts:"

seq "$REQUESTS" | xargs -P "$CONCURRENCY" -I {} \
  curl -s -o /dev/null -w "%{http_code}\n" -X POST \
    "$HOST/events/$event_id/reservations" \
    -H 'Content-Type: application/json' \
    -d '{"quantity":1}' \
  | sort | uniq -c

echo "Final state:"
curl -s "$HOST/events/$event_id"
echo
