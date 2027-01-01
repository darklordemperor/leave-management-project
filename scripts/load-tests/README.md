# k6 Load & Concurrency Tests

Validates API throughput, PostgreSQL connection pooling, Nginx rate limits, and multi-replica behavior under concurrent load.

## Run Against Local Docker Compose Stack

```bash
docker run --rm --network host \
  -v "${PWD}/scripts/load-tests:/scripts:ro" \
  grafana/k6:0.56.0 run /scripts/leave-load-test.js
```

All requests come from one address, so with the normal limits Nginx answers most of them with 429, and the test measures Nginx. To measure the API, set `API_RATE_LIMIT=1000r/s` and `API_RATE_BURST=1000` in `.env`, start the stack again, and add `-e MAX_RATE_LIMITED=0.01`: then the test fails when more than 1 % are refused. GitHub Actions does this every night (`.github/workflows/nightly-ops.yml`).

Override defaults with `-e BASE_URL=http://localhost:4200 -e ADMIN_USER=hradmin -e ADMIN_PASSWORD=Admin@123`.
