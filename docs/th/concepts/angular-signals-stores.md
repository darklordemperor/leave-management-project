# Angular Signals Stores

[README](../../../README.th.md#สถาปัตยกรรมระบบ) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-1-การสมัครสมาชิกและเข้าสู่ระบบ) · Frontend (Angular 22)

## Signal Store ของ Angular 22 จัดการเซสชัน ใบลา โควตาทีม และการแจ้งเตือนอย่างไร?

แทนที่จะเพิ่มเลเยอร์ Redux/NgRx ที่ซับซ้อนเกินจำเป็นสำหรับแอป 4 หน้าจอ ฝั่ง Frontend Angular 22 เก็บสถานะร่วมทั้งหมดไว้ใน **Signal Store** ระดับ Root 4 ตัวภายใต้ `frontend/src/app/core/`: `AuthStore`, `LeaveRequestStore`, `TeamStore` และ `NotificationStore` แต่ละตัวเปิดเผยค่า `signal()` และ `computed()` ให้เทมเพลตอ่านตรง ๆ และอัปเดตผ่านเมธอด `async` โดยใช้ `inject()` สำหรับ Dependency Injection

```mermaid
flowchart TD
    subgraph Core["frontend/src/app/core/ (Root Signal Stores)"]
        Auth["AuthStore\nsession, role, accessToken"]
        Leave["LeaveRequestStore\ncurrentRequests, nextCursor,\nsubmitting, lastError"]
        Team["TeamStore\navailability, fullDays (Set),\nlimit"]
        Notif["NotificationStore\nnotifications, unreadCount,\nSignalR HubConnection"]
    end
    Auth --> Notif
    Leave --> Emp["EmployeeLeaveComponent"]
    Team --> Emp
    Leave --> Mgr["ManagerRequestsComponent"]
    Team --> Mgr
    Notif --> Shell["App Shell Toolbar"]
    Auth --> Shell
```

## การทำงานในโปรเจกต์นี้

[auth.store.ts · L8–24](../../../frontend/src/app/core/auth.store.ts#L8-L24)

```ts
@Injectable({ providedIn: 'root' })
export class AuthStore {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private refreshing: Promise<string | null> | null = null;

  readonly session = signal<AuthSession | null>(null);
  readonly isAuthenticated = computed(() => this.session() !== null);
  readonly role = computed(() => this.session()?.role ?? null);
  readonly accessToken = computed(() => this.session()?.accessToken ?? null);

  async login(username: string, password: string): Promise<void> {
    const response = await firstValueFrom(
      this.http.post<ApiResponse<AuthResponse>>(`${API_BASE_URL}/api/auth/login`, { username, password }, { withCredentials: true })
    );
    this.setSession(this.requireData(response), username);
  }
```

ค่าที่คำนวณต่อยอด (`isAuthenticated`, `role`, `accessToken`) เป็น `computed()` signal เมื่อ `session` เปลี่ยนตอนล็อกอินหรือล็อกเอาต์ Angular จะอัปเดตทุกเทมเพลตและ `effect()` (เช่น `RoleVisibleDirective`) โดยอัตโนมัติโดยไม่ต้องจัดการ Subscription เอง

[team.store.ts · L11–48](../../../frontend/src/app/core/team.store.ts#L11-L48)

```ts
@Injectable({ providedIn: 'root' })
export class TeamStore {
  private readonly http = inject(HttpClient);
  private readonly authStore = inject(AuthStore);

  /** Null as long as it is not known, also after somebody else signed in. */
  readonly availability = linkedSignal<string | undefined, LeaveAvailability | null>({
    source: () => this.authStore.session()?.userId,
    computation: () => null
  });
  /** Only without a value to show: a refresh leaves the old one on the screen. */
  readonly availabilityLoading = signal(false);
  readonly fullDays = computed(() => new Set(this.availability()?.fullDays ?? []));
  /** Null means no limit, undefined that it is not known. */
  readonly limit = linkedSignal<string | undefined, number | null | undefined>({
    source: () => this.authStore.session()?.userId,
    computation: () => undefined
  });
  readonly limitLoading = signal(false);

  /** For the next year. Later days are only checked when the request is sent. */
  async loadAvailability(): Promise<void> {
    const from = new Date();
    const to = new Date(from);
    to.setDate(to.getDate() + 365);
    this.availabilityLoading.set(this.availability() === null);
    try {
      const response = await firstValueFrom(
        this.http.get<ApiResponse<LeaveAvailability>>(`${API_BASE_URL}/api/leave-availability`, {
          params: { from: toDateOnly(from), to: toDateOnly(to) }
        })
      );
      this.availability.set(response.data);
    } finally {
      this.availabilityLoading.set(false);
    }
  }
```

`TeamStore.fullDays` แปลงอาร์เรย์วันที่เต็มจาก API เป็น `Set<string>` เพื่อให้ตัวกรองปฏิทิน (`isFree`) ตรวจเช็กแต่ละวันได้ในเวลา O(1)

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **รีโหลดหน้าเว็บ**: `AuthStore.session` อยู่ในหน่วยความจำอย่างเดียวและไม่ถูกเขียนลง `localStorage` การรีโหลดจะรีเซ็ตค่าเป็น `null` จากนั้น Route Guard `signedIn` จะเรียก `/api/auth/refresh` ด้วย HttpOnly Cookie เพื่อกู้คืนเซสชัน หรือเปิดหน้าล็อกอินหากคุกกี้ใช้ไม่ได้แล้ว
- **เริ่มเชื่อมต่อการแจ้งเตือนไม่สำเร็จ**: `NotificationStore.start()` ใช้ `Promise.allSettled([this.load(), this.connect()])` และลองต่อ SignalR ใหม่อยู่เบื้องหลังอย่างเงียบ ๆ เพื่อไม่ให้รบกวนการทำงานหลักของแอป

## วิธีตรวจสอบ

```bash
cd frontend && npm test
```

ผลลัพธ์ที่คาดหวัง: ชุดทดสอบ Vitest (`auth.store.spec.ts`, `leave-request.store.spec.ts`) ยืนยันการอัปเดต Signal, การแปลงข้อความ Error และสถานะเซสชัน

หัวข้อที่เกี่ยวข้อง · [Auth Interceptor และการแชร์คำขอ Refresh](auth-interceptor-and-refresh-sharing.md) · [Optimistic UI และการกรองปฏิทิน](optimistic-ui-and-date-filtering.md)

---

ก่อนหน้า · [SignalR และ Redis Backplane](signalr-and-redis-backplane.md) · ถัดไป · [Auth Interceptor และการแชร์คำขอ Refresh](auth-interceptor-and-refresh-sharing.md)
