# Auth Interceptor และการแชร์คำขอ Refresh (Auth Interceptor and Refresh Sharing)

[README](../../../README.th.md#สถาปัตยกรรมระบบ) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-1-การสมัครสมาชิกและเข้าสู่ระบบ) · Frontend (Angular 22)

## HTTP Interceptor ลองส่งคำขอที่ได้ `401` ใหม่โดยแชร์การ Refresh Token เพียงครั้งเดียวได้อย่างไร?

เมื่อสุดาเปิดหน้า Employee Leave หลัง Access Token อายุ 60 นาทีหมดอายุ หน้าจอจะยิง API **2 เส้นพร้อมกัน** (`GET /api/leave-requests` และ `GET /api/leave-availability`) และทั้งคู่จะได้ `401 Unauthorized` เนื่องจาก Backend ใช้ Refresh Token Rotation ที่โทเค็นหนึ่งใช้ได้ **ครั้งเดียว** หากคำขอทั้งสองต่างคนต่างยิง `POST /api/auth/refresh` คำขอที่สองจะล้มเหลวด้วย `401 INVALID_REFRESH_TOKEN` และเด้งสุดากลับไปหน้าล็อกอิน

`authInterceptor` แนบ Bearer Token และ `withCredentials: true` ให้ทุกคำขอ `/api/` เมื่อเจอ `401` จะเรียก `AuthStore.refresh()` ซึ่ง **รวมทุกผู้เรียกที่เข้ามาพร้อมกันให้รอ `Promise` เดียวกัน** (`this.refreshing ??= ...`) เมื่อได้โทเค็นใหม่แล้ว คำขอที่รออยู่ทั้งหมดจะยิงซ้ำ 1 ครั้งด้วย Bearer Token ใหม่

```mermaid
sequenceDiagram
    participant C1 as GET /api/leave-requests
    participant C2 as GET /api/leave-availability
    participant Int as authInterceptor
    participant AS as AuthStore.refresh()
    participant API as POST /api/auth/refresh

    C1->>Int: Bearer หมดอายุ -> 401
    C2->>Int: Bearer หมดอายุ -> 401
    Int->>AS: refresh() (ครั้งที่ 1)
    AS->>API: ยิง Refresh เพียงครั้งเดียว (HttpOnly cookie)
    Int->>AS: refresh() (ครั้งที่ 2 — ใช้ Promise เดิม)
    API-->>AS: 200 OK (accessToken ใหม่ + คุกกี้ใหม่)
    AS-->>Int: ส่งคืน newToken ให้ทั้ง 2 คำขอ
    Int->>C1: ยิงซ้ำด้วย Bearer ใหม่ -> 200 OK
    Int->>C2: ยิงซ้ำด้วย Bearer ใหม่ -> 200 OK
```

## การทำงานในโปรเจกต์นี้

[auth.interceptor.ts · L7–40](../../../frontend/src/app/core/auth.interceptor.ts#L7-L40)

```ts
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const authStore = inject(AuthStore);
  const token = authStore.accessToken();
  const isApiRequest = request.url.startsWith(`${API_BASE_URL}/api/`);
  const isRefreshRequest = request.url.endsWith('/api/auth/refresh');

  const authRequest = token && isApiRequest
    ? request.clone({
        setHeaders: { Authorization: `Bearer ${token}` },
        withCredentials: true
      })
    : request.clone({ withCredentials: isApiRequest });

  return next(authRequest).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status !== 401 || isRefreshRequest || !isApiRequest) {
        return throwError(() => error);
      }

      return from(authStore.refresh()).pipe(
        switchMap((newToken) => {
          if (!newToken) {
            return throwError(() => error);
          }

          return next(request.clone({
            setHeaders: { Authorization: `Bearer ${newToken}` },
            withCredentials: true
          }));
        })
      );
    })
  );
};
```

การเช็ก `isRefreshRequest` กันไม่ให้เกิดลูปไม่รู้จบหาก `/api/auth/refresh` เองคืน `401` และการเรียก `next(request.clone(...))` ตรง ๆ ทำให้แต่ละคำขอลองใหม่ไม่เกิน 1 ครั้ง

[auth.store.ts · L42–61](../../../frontend/src/app/core/auth.store.ts#L42-L61)

```ts
  /** Requests that fail at the same time share one refresh, because a refresh token works only once. */
  refresh(): Promise<string | null> {
    this.refreshing ??= this.requestNewTokens().finally(() => (this.refreshing = null));
    return this.refreshing;
  }

  private async requestNewTokens(): Promise<string | null> {
    try {
      const response = await firstValueFrom(
        this.http.post<ApiResponse<AuthResponse>>(`${API_BASE_URL}/api/auth/refresh`, {}, { withCredentials: true })
      );
      const auth = this.requireData(response);
      this.setSession(auth, this.session()?.username ?? this.readTokenClaim(auth.accessToken, 'username'));
      return auth.accessToken;
    } catch {
      this.clear();
      await this.router.navigateByUrl('/auth/login');
      return null;
    }
  }
```

ตัวดำเนินการ `this.refreshing ??= ...` รับประกันว่ามีคำขอ Refresh ทำงานอยู่ได้ทีละ 1 รายการภายในแท็บเดียวกัน และ `.finally(() => (this.refreshing = null))` ล้างช่องว่างทันทีที่เสร็จสิ้น

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **Refresh Token หมดอายุหรือถูกเพิกถอน**: `requestNewTokens()` ล้าง `AuthStore`, พาไป `/auth/login` และคืนค่า `null` ให้ `401` เดิมส่งกลับไปยังผู้เรียก
- **ข้อจำกัดข้ามแท็บเบราว์เซอร์**: การแชร์ Promise ทำได้เฉพาะภายในแท็บเดียว หากเปิด 2 แท็บที่ใช้คุกกี้เดียวกันและทั้งคู่ยิง Refresh พร้อมกันในเสี้ยววินาที ยังอาจเกิดการชนกันของการหมุนเวียนโทเค็นได้

## วิธีตรวจสอบ

```bash
cd frontend && npm test
```

ผลลัพธ์ที่คาดหวัง: `auth.store.spec.ts` ผ่านทั้งหมด ยืนยันการแชร์ Refresh และการล้างสถานะเมื่อล็อกเอาต์

หัวข้อที่เกี่ยวข้อง · [การหมุนเวียน Refresh Token](refresh-token-rotation.md) · [Angular Signals Stores](angular-signals-stores.md)

---

ก่อนหน้า · [Angular Signals Stores](angular-signals-stores.md) · ถัดไป · [การแสดงผลตามบทบาทและเส้นทาง](role-visibility-and-routing.md)
