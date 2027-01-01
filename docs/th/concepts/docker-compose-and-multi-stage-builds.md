# Docker Compose และ Multi-Stage Builds (Docker Compose and Multi-Stage Builds)

[README](../../../README.th.md#การรันด้วย-docker) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ภาพรวมสถาปัตยกรรม) · โครงสร้างพื้นฐานและ Reverse Proxy

## Multi-Stage Dockerfile และ Compose Profiles ช่วยรันทั้งระบบโดยไม่ต้องเปิดพอร์ต API บนโฮสต์ได้อย่างไร?

การใส่ .NET 10 SDK หรือ Node.js 26 ลงในคอนเทนเนอร์รันจริงทำให้อิมเมจใหญ่และเพิ่มพื้นที่เสี่ยงด้านความปลอดภัย ขณะเดียวกันนักพัฒนาต้องการให้ `docker compose up --build` เปิดระบบหลัก (PostgreSQL, Kafka, Redis, API 2 Replica และ Nginx) ได้ทันที โดยแยกเครื่องมือ Monitoring (Prometheus, Grafana, Jaeger และ Exporters) ไว้เปิดเมื่อต้องการ

ทั้ง `backend/Dockerfile` และ `frontend/Dockerfile` ใช้ **Multi-Stage Build**: ขั้นตอนที่ 1 คอมไพล์โค้ด (`dotnet/sdk:10.0` หรือ `node:26-alpine`) ขั้นตอนที่ 2 คัดลอกเฉพาะไฟล์ผลลัพธ์ลง Runtime อิมเมจขนาดเล็ก (`dotnet/aspnet:10.0` หรือ `nginx:1.30-alpine`) ใน `docker-compose.yml` เซอร์วิส `backend` **ไม่เปิดพอร์ตออกโฮสต์** (เข้าผ่าน Nginx เท่านั้น) และคอนเทนเนอร์ Monitoring ทั้ง 5 ตัวอยู่ใน `profiles: ["monitoring"]`

```mermaid
flowchart LR
    subgraph BackendBuild["backend/Dockerfile"]
        B1["Stage 1: dotnet/sdk:10.0\nrestore csproj -> publish Release"] --> B2["Stage 2: dotnet/aspnet:10.0\n+ curl สำหรับ /health"]
    end
    subgraph FrontendBuild["frontend/Dockerfile"]
        F1["Stage 1: node:26-alpine\nnpm ci -> npm run build"] --> F2["Stage 2: nginx:1.30-alpine\nnginx.conf.template + /browser"]
    end
```

## การทำงานในโปรเจกต์นี้

[Dockerfile · L1–29](../../../backend/Dockerfile#L1-L29)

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
RUN dotnet restore LeaveManagement.API/LeaveManagement.API.csproj

COPY LeaveManagement.API/ LeaveManagement.API/
COPY Modules/ Modules/
RUN dotnet publish LeaveManagement.API/LeaveManagement.API.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "LeaveManagement.API.dll"]
```

การคัดลอกเฉพาะไฟล์ `.csproj` และ `Directory.Build.props` ก่อน `dotnet restore` ช่วยให้ Docker แคชเลเยอร์ NuGet ไว้ได้ดี เวลาแก้โค้ดจึงไม่ต้องดาวน์โหลดแพ็กเกจใหม่ และติดตั้ง `curl` ในอิมเมจ Runtime เพื่อให้ Healthcheck ของ Docker ยิงตรวจ `http://localhost:8080/health` ได้

[docker-compose.yml · L66–97](../../../docker-compose.yml#L66-L97)

```yaml
  # Has no port of its own on the host: everything goes through Nginx in "frontend"
  backend:
    build:
      context: ./backend
    deploy:
      replicas: ${BACKEND_REPLICAS:-2}
    env_file:
      - .env
    environment:
      ASPNETCORE_URLS: http://+:8080
      DOTNET_ENVIRONMENT: Docker
      KAFKA_BOOTSTRAP_SERVERS: kafka:29092
      REDIS_CONNECTION: redis:6379
      OTLP_TRACES_ENDPOINT: http://jaeger:4318/v1/traces
      OTLP_METRICS_ENDPOINT: http://prometheus:9090/api/v1/otlp/v1/metrics
    depends_on:
      postgres:
        condition: service_healthy
      kafka:
        condition: service_started
      redis:
        condition: service_started
    healthcheck:
      test: ["CMD-SHELL", "curl -f http://localhost:8080/health || exit 1"]
      interval: 30s
      timeout: 10s
      retries: 3
      start_period: 20s
```

สังเกตเงื่อนไข `depends_on`: `backend` รอให้ `postgres` เป็น `service_healthy` ก่อน แต่รอเพียง `service_started` สำหรับ `kafka` และ `redis` แสดงให้เห็นว่า API สามารถทำงานต่อได้แม้ Kafka หรือ Redis ยังไม่พร้อม Kafka เปิด Listener 2 ตัวคือ `INTERNAL://kafka:29092` สำหรับคอนเทนเนอร์ และ `HOST://localhost:9095` สำหรับการรัน API บนเครื่องโฮสต์

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **ไม่มีไฟล์ `.env`**: `docker compose up` จะล้มเหลวเพราะ `postgres` และ `backend` อ่าน `env_file: - .env` ให้คัดลอก `.env.example` เป็น `.env` ก่อน
- **ข้อมูลถาวร (Volumes)**: `postgres_data` และ `kafka_data` ยังคงอยู่เมื่อรีสตาร์ต (`docker compose down` เก็บไว้ แต่ `docker compose down -v` จะลบข้อมูลทั้งหมด)
- **ข้อจำกัดด้านการสำรองข้อมูล (ที่ทราบ)**: ยังไม่มีสคริปต์ `pg_dump`, WAL Archiving หรือ PITR ใน Repository นี้

## วิธีตรวจสอบ

```bash
docker compose config --quiet
```

ผลลัพธ์ที่คาดหวัง: ตรวจสอบไวยากรณ์ของ `docker-compose.yml` และการแทนค่าตัวแปรเมื่อมี `.env` (Exit code 0)

หัวข้อที่เกี่ยวข้อง · [Nginx Reverse Proxy และการจำกัดอัตราคำขอ](nginx-proxy-and-rate-limiting.md) · [Health Checks และการสลับเครื่องเมื่อล่ม](health-checks-and-failover.md)

---

ก่อนหน้า · [Nginx Reverse Proxy และการจำกัดอัตราคำขอ](nginx-proxy-and-rate-limiting.md) · ถัดไป · [Health Checks และการสลับเครื่องเมื่อล่ม](health-checks-and-failover.md)
