# Optimistic UI และการกรองปฏิทิน (Optimistic UI and Date Filtering)

[README](../../../README.th.md#โควตาการลาพร้อมกันของทีม) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-2-การยื่นและแก้ไขใบลา) · Frontend (Angular 22)

## Frontend ปิดวันที่โควตาทีมเต็มบนปฏิทิน และย้อนกลับรายการอนุมัติเมื่อเซิร์ฟเวอร์ปฏิเสธได้อย่างไร?

รายละเอียด UX สองจุดที่ช่วยให้ใช้งานลื่นไหลมากคือ:
1. ตอนสุดาเลือกวันลาพักร้อน เธอควรเห็นทันทีว่าวันไหนทีมเต็มแล้ว **ก่อน** กดส่งใบลา — ยกเว้นเมื่อเธอเปลี่ยนประเภทเป็น `Sick` (ลาป่วย) ซึ่งไม่ติดโควตาทีม
2. ตอนสมชายกด **Approve** บนคิวใบลา การเอาแถวนั้นออกจากตารางทันทีทำให้หน้าจอดูตอบสนองไวมาก — โดยมีเงื่อนไขว่าต้องคืนแถวกลับมาแสดงทันทีหากเซิร์ฟเวอร์ตอบกลับ `409 CONCURRENT_MODIFICATION`

`EmployeeLeaveComponent` แปลงค่าของ Reactive Form เป็น Signal ด้วย `toSignal()` เพื่อป้อนให้ `[matDatepickerFilter]` ของ Angular Material ขณะที่ `LeaveRequestStore.approveOptimistic()` เก็บ Snapshot รายการเดิมไว้ก่อนลบแถวออก และย้อนกลับทันทีหาก HTTP ล้มเหลว

```mermaid
flowchart LR
    subgraph Emp["ปฏิทินเลือกวันลาของพนักงาน"]
        LT["value of the form\n(toSignal)"] --> Lim["limited = computed(\ncountsForTeamLimit)"]
        Lim --> Filter["isFree = computed(\n!fullDays.has(day))"]
        Filter --> Cal["MatDatepicker\nปิดวันเต็มเป็นสีเทา"]
    end
    subgraph Mgr["การอนุมัติแบบ Optimistic ของผู้จัดการ"]
        Click["กด Approve"] --> Remove["ลบแถวออกจาก Signal ทันที\n(เก็บ Snapshot เดิมไว้)"]
        Remove --> Patch["PATCH /approve?version=N"]
        Patch -->|200 OK| Done["ลบแถวถาวร"]
        Patch -->|409 / Error| Rollback["คืน Snapshot เดิม +\nแสดงข้อความแจ้งเตือน"]
    end
```

## การทำงานในโปรเจกต์นี้

[employee-leave.component.ts · L254–266](../../../frontend/src/app/employee/employee-leave.component.ts#L254-L266)

```ts
  /** A date is null while its text is not a date. */
  readonly value = toSignal(
    this.form.valueChanges.pipe(map(() => this.form.getRawValue())),
    { initialValue: this.form.getRawValue() }
  );

  /** Nobody plans to be sick, so the limit of the team does not apply then. */
  readonly limited = computed(() => this.leaveTypes.find(this.value().leaveType)?.countsForTeamLimit !== false);
  /** The API checks again, because somebody else can be faster. */
  readonly isFree = computed(() => {
    const full = this.limited() ? this.team.fullDays() : new Set<string>();
    return (day: Date | null) => !day || !full.has(toDateOnly(day));
  });
```

ทุกครั้งที่เปลี่ยน `leaveType` ระหว่าง `Annual`/`Personal` กับ `Sick` หรือเมื่อ `TeamStore.loadAvailability()` อัปเดตวันที่เต็มในรอบ 365 วันถัดไป ตัว `isFree` จะคำนวณใหม่และ Angular Material จะเปิดหรือปิดวันเหล่านั้นทันที หลังการยื่นทุกครั้ง (แม้ไม่สำเร็จ) `submit()` จะเรียก `team.loadAvailability()` ซ้ำเพื่อให้เห็นวันที่เพิ่งเต็ม

[leave-request.store.ts · L89–102](../../../frontend/src/app/core/leave-request.store.ts#L89-L102)

```ts
  /** The version makes the API refuse the decision when the employee changed the request meanwhile. */
  async approveOptimistic({ id, version }: LeaveRequest): Promise<boolean> {
    const previous = this.currentRequests();
    this.currentRequests.update((requests) => requests.filter((request) => request.id !== id));

    try {
      await firstValueFrom(this.http.patch(`${API_BASE_URL}/api/leave-requests/${id}/approve`, null, { params: { version } }));
      return true;
    } catch (error) {
      this.currentRequests.set(previous);
      this.lastError.set(this.mapError(error));
      return false;
    }
  }
```

การแนบ `{ params: { version } }` เชื่อม Optimistic UI เข้ากับการตรวจ `xmin` ฝั่ง PostgreSQL โดยตรง หากพนักงานแก้ไขใบลาระหว่างที่ผู้จัดการกำลังดูอยู่ เซิร์ฟเวอร์จะคืน `409 CONCURRENT_MODIFICATION` แล้ว `approveOptimistic` จะคืน `previous` กลับมาพร้อมข้อความ `"Please refresh and retry"`

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **เพื่อนร่วมทีมแย่งที่ว่างสุดท้ายไปก่อน**: แม้ `isFree` จะยอมให้กดส่ง แต่ Backend ที่ล็อก `ManagerProfile` จะปฏิเสธด้วย `409 TEAM_DAY_FULL` และ Frontend จะรีโหลด Availability เพื่อปิดวันนั้นเป็นสีเทา
- **วันที่เกิน 365 วันข้างหน้า**: `TeamStore.loadAvailability()` ดึงข้อมูลล่วงหน้า 365 วัน วันหลังจากนั้นจะถูกตรวจสอบที่ API ตอนยื่นคำขอ

## วิธีตรวจสอบ

```bash
cd frontend && npm test
```

ผลลัพธ์ที่คาดหวัง: `employee-leave.component.spec.ts`, `leave-request.store.spec.ts` และ `date-only.spec.ts` ผ่านทั้งหมด

หัวข้อที่เกี่ยวข้อง · [โควตาการลาพร้อมกันของทีม](team-leave-limit.md) · [Optimistic Concurrency ด้วย xmin](optimistic-concurrency-xmin.md)

---

ก่อนหน้า · [การแสดงผลตามบทบาทและเส้นทาง](role-visibility-and-routing.md) · ถัดไป · [Nginx Reverse Proxy และการจำกัดอัตราคำขอ](nginx-proxy-and-rate-limiting.md)
