# Nginx Proxy and Rate Limiting

[README](../../README.md#several-backends) · [Guide](../concepts.md#architecture-overview) · Infrastructure & Reverse Proxy

## How does Nginx serve the Angular SPA, load-balance API replicas, proxy WebSockets, and enforce rate limits?

In Docker Compose, neither ASP.NET Core replica exposes a port on the host machine. Every browser request enters through a single **Nginx 1.29** container (`frontend/nginx.conf.template`, mapped to `FRONTEND_PORT`, default `4200`). This eliminates CORS entirely (same-origin for SPA, REST, and SignalR), adds security headers, shields login/register endpoints from brute-force attempts, and balances traffic across dynamic Docker replicas.

```mermaid
flowchart LR
    Browser["Browser (:4200)"] --> Nginx["Nginx 1.29"]
    Nginx -->|"/api/auth/(login|register)"| RL1["zone=login\n10r/m, burst 10"] --> Pool["upstream backend\nDocker DNS 127.0.0.11\n300ms failover"]
    Nginx -->|"/api/* & /openapi/*"| RL2["zone=api\n20r/s, burst 60"] --> Pool
    Nginx -->|"/hubs/*"| WS["WebSocket Upgrade\n(error_log crit, no query log)"] --> Pool
    Nginx -->|"-[A-Z0-9]{8}.(js|css)"| Cache["Static 1y cache"]
    Nginx -->|"/* (SPA routes)"| SPA["try_files $uri /index.html\nexpires -1"]
```

## How the project implements it

[nginx.conf.template · L4–18](../../frontend/nginx.conf.template#L4-L18)

```nginx
# Without the query string, because the hub gets its access token there
log_format without_query '$remote_addr [$time_iso8601] "$request_method $uri" $status $request_time '
                         'backend=$upstream_addr backend_status=$upstream_status';

limit_req_zone $binary_remote_addr zone=login:10m rate=${LOGIN_RATE_LIMIT};
limit_req_zone $binary_remote_addr zone=api:10m rate=${API_RATE_LIMIT};
limit_req_status 429;

upstream backend {
    # Asks the DNS of Docker again, so backends can come, go, and get other addresses
    zone backend 64k;
    resolver 127.0.0.11 valid=5s ipv6=off;
    server backend:8080 resolve max_fails=1 fail_timeout=5s;
    keepalive 16;
}
```

Three production-grade details stand out:
1. **`log_format without_query`** uses `$uri` instead of `$request_uri` so SignalR's `?access_token=` query string is never written to Nginx access logs.
2. **Dynamic Docker DNS (`resolver 127.0.0.11 valid=5s` + `resolve`)** allows Nginx to discover scaled or restarted `backend` containers without needing an Nginx reload.
3. **Two `limit_req_zone` buckets** protect `/api/auth/login` and `/api/auth/register` strictly (`10r/m`, burst `10` by default) while allowing generous bursts (`20r/s`, burst `60`) for normal API usage.

[nginx.conf.template · L46–70](../../frontend/nginx.conf.template#L46-L70)

```nginx
    # ASP.NET Core ignores upper and lower case and a slash at the end, so this has to do the same
    location ~* ^/api/auth/(login|register)/?$ {
        limit_req zone=login burst=${LOGIN_RATE_BURST} nodelay;
        proxy_pass http://backend;
    }

    location /api/ {
        limit_req zone=api burst=${API_RATE_BURST} nodelay;
        proxy_pass http://backend;
    }

    location /openapi/ {
        limit_req zone=api burst=${API_RATE_BURST} nodelay;
        proxy_pass http://backend;
    }

    location /hubs/ {
        limit_req zone=api burst=${API_RATE_BURST} nodelay;
        # Errors would be logged with the access token
        error_log /dev/stderr crit;
        proxy_set_header Host $http_host;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_pass http://backend;
    }
```

Because `location ~* ^/api/auth/(login|register)/?$` is case-insensitive and allows a trailing slash, callers cannot bypass the strict login rate limit by requesting `/API/AUTH/LOGIN/`. Content-hashed JS/CSS bundles are cached for 1 year (`expires 1y`), while `index.html` uses `expires -1` with `try_files $uri /index.html` so deep SPA routes work on refresh.

## What happens when it fails?

- **Rate limit exceeded**: Nginx intercepts `429` with `@too_many_requests`, returning `Retry-After: 60` and the standard JSON envelope with `code: "TOO_MANY_REQUESTS"`.
- **No HTTPS (known limitation)**: Nginx listens on plain HTTP port 80. Before public deployment, terminate TLS in Nginx or an upstream proxy, configure `real_ip_header` / `set_real_ip_from` so shared proxies do not collide in rate-limit zones, and enable `Secure = true` on the refresh cookie.

## What to check

After running `docker compose up --build`, verify headers and routing:

```bash
curl -i http://localhost:4200/api/
```

Expected result: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, and `Referrer-Policy: same-origin` headers on responses.

Related · [Health Checks and Failover](health-checks-and-failover.md) · [Docker Compose and Multi-Stage Builds](docker-compose-and-multi-stage-builds.md)

---

Previous · [Optimistic UI and Date Filtering](optimistic-ui-and-date-filtering.md) · Next · [Docker Compose and Multi-Stage Builds](docker-compose-and-multi-stage-builds.md)
