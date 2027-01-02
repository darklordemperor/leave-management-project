# Docker Compose and Multi-Stage Builds

[README](../../README.md#run-with-docker) · [Guide](../concepts.md#architecture-overview) · Infrastructure & Reverse Proxy

## How do multi-stage Dockerfiles and Compose profiles run the stack with zero host API ports?

Shipping the .NET 10 SDK or Node.js 26 toolchain into production containers bloats images and expands the attack surface. At the same time, developers want `docker compose up --build` to start the core stack (PostgreSQL, Kafka, Redis, two API replicas, and Nginx) immediately, while keeping heavy monitoring tools (Prometheus, Grafana, Jaeger, and exporters) opt-in.

Both `backend/Dockerfile` and `frontend/Dockerfile` use **multi-stage builds**: stage 1 compiles the application (`dotnet/sdk:10.0` or `node:26-alpine`), and stage 2 copies only the published output into a minimal runtime (`dotnet/aspnet:10.0` or `nginx:1.30-alpine`). In `docker-compose.yml`, the `backend` service publishes **no host port** (reachable only via Nginx), and all 5 monitoring containers belong to `profiles: ["monitoring"]`.

```mermaid
flowchart LR
    subgraph BackendBuild["backend/Dockerfile"]
        B1["Stage 1: dotnet/sdk:10.0\nrestore csproj -> publish Release"] --> B2["Stage 2: dotnet/aspnet:10.0\n+ curl for /health"]
    end
    subgraph FrontendBuild["frontend/Dockerfile"]
        F1["Stage 1: node:26-alpine\nnpm ci -> npm run build"] --> F2["Stage 2: nginx:1.30-alpine\nnginx.conf.template + /browser"]
    end
```

## How the project implements it

[Dockerfile · L1–34](../../backend/Dockerfile#L1-L34)

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Only the project files first, so that Docker restores again only when they change
COPY LeaveManagement.API/LeaveManagement.API.csproj LeaveManagement.API/
COPY Modules/Directory.Build.props Modules/
COPY Modules/LeaveManagement.Admin/LeaveManagement.Admin.csproj Modules/LeaveManagement.Admin/
COPY Modules/LeaveManagement.Identity/LeaveManagement.Identity.csproj Modules/LeaveManagement.Identity/
COPY Modules/LeaveManagement.Leave/LeaveManagement.Leave.csproj Modules/LeaveManagement.Leave/
COPY Modules/LeaveManagement.Notifications/LeaveManagement.Notifications.csproj Modules/LeaveManagement.Notifications/
COPY Modules/LeaveManagement.Shared/LeaveManagement.Shared.csproj Modules/LeaveManagement.Shared/
# Only for this kind of computer: packages also bring files for Windows and macOS
RUN dotnet restore LeaveManagement.API/LeaveManagement.API.csproj --use-current-runtime

COPY LeaveManagement.API/ LeaveManagement.API/
COPY Modules/ Modules/
RUN dotnet publish LeaveManagement.API/LeaveManagement.API.csproj -c Release -o /app/publish \
    --use-current-runtime --self-contained false --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get upgrade -y \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

COPY --from=build /app/publish .
# A user without rights, which the image brings along (1654)
USER $APP_UID
ENTRYPOINT ["dotnet", "LeaveManagement.API.dll"]
```

Copying only `.csproj` files and `Directory.Build.props` before `dotnet restore` maximizes Docker layer caching so code edits do not re-download NuGet packages. `curl` is installed in the runtime stage specifically so Docker's `healthcheck` can probe `http://localhost:8080/health`.

[docker-compose.yml · L111–164](../../docker-compose.yml#L111-L164)

```yaml
  # Has no port of its own on the host: everything goes through Nginx in "frontend"
  backend:
    <<: *safe
    # Also for images from before they chose this user themselves
    user: "1654:1654"
    read_only: true
    # For uploads and the .NET runtime
    tmpfs: ["/tmp:size=256m"]
    build:
      context: ./backend
    deploy:
      replicas: ${BACKEND_REPLICAS:-2}
      # For each of them
      resources:
        limits:
          memory: ${BACKEND_MEMORY:-1g}
          cpus: "${BACKEND_CPUS:-2}"
    env_file:
      - .env
    environment:
      ASPNETCORE_URLS: http://+:8080
      DOTNET_ENVIRONMENT: Docker
      KAFKA_BOOTSTRAP_SERVERS: kafka:29092
      REDIS_CONNECTION: redis:6379
      SMTP_HOST: ${SMTP_HOST:-mailpit}
      SMTP_PORT: ${SMTP_PORT:-1025}
      # Where the links in emails lead
      APP_BASE_URL: ${APP_BASE_URL:-http://localhost:${FRONTEND_PORT:-4200}}
      # Not used when .env has ATTACHMENTS_S3_BUCKET
      ATTACHMENTS_DIR: /var/lib/leave-management/attachments
      OTLP_TRACES_ENDPOINT: http://jaeger:4318/v1/traces
      OTLP_METRICS_ENDPOINT: http://prometheus:9090/api/v1/otlp/v1/metrics
    volumes:
      # Every backend needs the same files, and they have to outlive the containers
      - attachments_data:/var/lib/leave-management/attachments
    depends_on:
      attachments-owner:
        condition: service_completed_successfully
      postgres:
        condition: service_healthy
      kafka:
        condition: service_started
      redis:
        condition: service_started
      s3:
        condition: service_healthy
        # Only there with the profile "s3"
        required: false
    healthcheck:
      test: ["CMD-SHELL", "curl -f http://localhost:8080/health || exit 1"]
      interval: 30s
      timeout: 10s
      retries: 3
      start_period: 20s
```

Notice the `depends_on` conditions: `backend` waits for `postgres` to be `service_healthy` (it cannot boot without the DB), but only `service_started` for `kafka` and `redis`—proving the API degrades gracefully when Kafka or Redis starts later. Kafka exposes two listeners: `INTERNAL://kafka:29092` for Docker containers and `HOST://localhost:9095` for running the API on the host during local development.

## What happens when it fails?

- **Missing `.env` file**: `docker compose up` fails because `backend` loads `env_file: - .env`. Copy `.env.example` to `.env` first. `postgres` only gets its three values, so that another change in `.env` does not restart the database.
- **Persistent volumes**: `postgres_data` and `kafka_data` survive container restarts (`docker compose down` preserves them; `docker compose down -v` wipes them).
- **Backups**: The profile `backup` copies every change and a nightly backup, encrypted, to S3. See [scripts/backup](../../scripts/backup/README.md).

## What to check

```bash
docker compose config --quiet
```

Expected result: Validates `docker-compose.yml` syntax and variable interpolation when `.env` is present (exit code 0).

Related · [Nginx Proxy and Rate Limiting](nginx-proxy-and-rate-limiting.md) · [Health Checks and Failover](health-checks-and-failover.md)

---

Previous · [Nginx Proxy and Rate Limiting](nginx-proxy-and-rate-limiting.md) · Next · [Health Checks and Failover](health-checks-and-failover.md)
