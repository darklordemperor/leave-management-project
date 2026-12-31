# k6 Load & Concurrency Tests

Validates API throughput, PostgreSQL connection pooling, Nginx rate limits, and multi-replica behavior under concurrent load.

## Run Against Local Docker Compose Stack

```bash
docker run --rm --network host \
  -v "${PWD}/scripts/load-tests:/scripts:ro" \
  grafana/k6:0.56.0 run /scripts/leave-load-test.js
```

Override defaults with `-e BASE_URL=http://localhost:4200 -e ADMIN_USER=hradmin -e ADMIN_PASSWORD=Admin@123`.
