# Nginx Reverse Proxy และการจำกัดอัตราคำขอ (Nginx Proxy and Rate Limiting)

[README](../../../README.th.md#การทำงานหลาย-backend-พร้อมกัน) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ภาพรวมสถาปัตยกรรม) · โครงสร้างพื้นฐานและ Reverse Proxy

## Nginx ทำหน้าที่เสิร์ฟ Angular SPA, กระจายโหลด API, ส่งต่อ WebSocket และจำกัดอัตราคำขอได้อย่างไร?

ใน Docker Compose ไม่มี ASP.NET Core Replica ตัวใดเปิดพอร์ตบนเครื่องโฮสต์ คำขอทั้งหมดจากเบราว์เซอร์เข้าผ่าน **Nginx 1.29** เพียงจุดเดียว (`frontend/nginx.conf.template`, พอร์ต `FRONTEND_PORT` ค่าเริ่มต้น `4200`) วิธีนี้ตัดปัญหา CORS ออกไปทั้งหมด (เพราะ SPA, REST และ SignalR อยู่ Origin เดียวกัน) เพิ่ม Security Headers ป้องกันการเดารหัสผ่านด้วย Rate Limit และกระจายโหลดไปยัง Backend Replica ที่เปลี่ยนแปลงได้

```mermaid
flowchart LR
    Browser["เบราว์เซอร์ (:4200)"] --> Nginx["Nginx 1.29"]
    Nginx -->|"/api/auth/(login|register)"| RL1["zone=login\n10r/m, burst 10"] --> Pool["upstream backend\nDocker DNS 127.0.0.11\n300ms failover"]
    Nginx -->|"/api/* & /openapi/*"| RL2["zone=api\n20r/s, burst 60"] --> Pool
    Nginx -->|"/hubs/*"| WS["WebSocket Upgrade\n(error_log crit, ไม่บันทึก query)"] --> Pool
    Nginx -->|"-[A-Z0-9]{8}.(js|css)"| Cache["แคชไฟล์คงที่ 1 ปี"]
    Nginx -->|"/* (SPA routes)"| SPA["try_files $uri /index.html\nexpires -1"]
```

## การทำงานในโปรเจกต์นี้

[nginx.conf.template · L4–18](../../../frontend/nginx.conf.template#L4-L18)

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

รายละเอียดสำคัญ 3 จุดในไฟล์ตั้งค่านี้:
1. **`log_format without_query`** ใช้ `$uri` แทน `$request_uri` เพื่อไม่ให้ `?access_token=` ของ SignalR หลุดลง Access Log
2. **Dynamic Docker DNS (`resolver 127.0.0.11 valid=5s` + `resolve`)** ทำให้ Nginx ค้นพบคอนเทนเนอร์ `backend` ที่เพิ่มหรือรีสตาร์ตได้เองโดยไม่ต้อง Reload Nginx
3. **`limit_req_zone` 2 โซน** คุม `/api/auth/login` และ `/api/auth/register` อย่างเข้มงวด (`10r/m`, burst `10`) ขณะที่ API อื่นให้โควตาสูงกว่า (`20r/s`, burst `60`)

[nginx.conf.template · L46–70](../../../frontend/nginx.conf.template#L46-L70)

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

การใช้ `location ~* ^/api/auth/(login|register)/?$` แบบไม่สนตัวพิมพ์เล็ก-ใหญ่และรองรับ `/` ท้ายเส้นทาง กันไม่ให้ผู้เรียกเลี่ยง Rate Limit ด้วยการยิง `/API/AUTH/LOGIN/` ส่วนไฟล์ JS/CSS ที่มีแฮชในชื่อถูกแคช 1 ปี (`expires 1y`) ขณะที่ `index.html` ใช้ `expires -1` คู่กับ `try_files $uri /index.html` เพื่อให้รีเฟรชหน้า SPA ได้ไม่ติด 404

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **เกินอัตราที่กำหนด**: Nginx ส่งต่อไปที่ `@too_many_requests` ตอบกลับ `429`, Header `Retry-After: 60` และ JSON Envelope มาตรฐานพร้อม `code: "TOO_MANY_REQUESTS"`
- **ยังไม่มี HTTPS (ข้อจำกัดที่ทราบ)**: Nginx รับ HTTP พอร์ต 80 ธรรมดา ก่อนเปิดใช้งานจริงภายนอก ต้องเพิ่มใบรับรอง TLS ที่ Nginx หรือ Proxy ด้านหน้า ตั้งค่า `real_ip_header` / `set_real_ip_from` และเปิด `Secure = true` บนคุกกี้ Refresh Token

## วิธีตรวจสอบ

หลังรัน `docker compose up --build` ตรวจ Header และเส้นทาง:

```bash
curl -i http://localhost:4200/api/
```

ผลลัพธ์ที่คาดหวัง: เห็น Header `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY` และ `Referrer-Policy: same-origin`

หัวข้อที่เกี่ยวข้อง · [Health Checks และการสลับเครื่องเมื่อล่ม](health-checks-and-failover.md) · [Docker Compose และ Multi-Stage Builds](docker-compose-and-multi-stage-builds.md)

---

ก่อนหน้า · [Optimistic UI และการกรองปฏิทิน](optimistic-ui-and-date-filtering.md) · ถัดไป · [Docker Compose และ Multi-Stage Builds](docker-compose-and-multi-stage-builds.md)
