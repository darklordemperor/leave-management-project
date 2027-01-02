# การแสดงผลตามบทบาทและเส้นทาง (Role Visibility and Routing)

[README](../../../README.th.md#ภาพรวมโปรเจกต์) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-1-การสมัครสมาชิกและเข้าสู่ระบบ) · Frontend (Angular 22)

## UI ปรับเมนูตามบทบาทของผู้ใช้โดยยังคงพึ่งพา API เป็นผู้บังคับใช้สิทธิ์หลักได้อย่างไร?

Employee ควรเห็นเมนู **My Leave**, Manager ควรเห็น **Team Requests** และ HRAdmin ควรเห็น **Admin** โดยไม่ต้องเขียนแถบเมนูซ้ำ 3 ชุด ขณะเดียวกันการซ่อนปุ่มใน Angular เป็นเพียงเรื่องความสะดวกของ UX ไม่ใช่ระบบรักษาความปลอดภัย

แอป Angular 22 ใช้ Standalone Component ที่ผูกไว้ใน `app.routes.ts` มี Route Guard `signedIn(...roles)` เมนูใน `app.ts` ที่คำนวณจาก `AuthStore.role()` และ Structural Directive `[appRoleVisible]` ที่เลือกส่วนของ Dashboard ตามบทบาท ส่วน Backend Minimal API ยังคงเป็นด่านบังคับใช้สิทธิ์ที่แท้จริงเสมอ

```mermaid
flowchart LR
    Role["AuthStore.role()\n(Signal)"] --> Effect["RoleVisibleDirective effect()"]
    Effect -->|บทบาทอยู่ในรายการที่อนุญาต| Render["ViewContainerRef.createEmbeddedView()"]
    Effect -->|ไม่มีสิทธิ์ / ยังไม่ล็อกอิน| Clear["ViewContainerRef.clear()"]
    URL["พิมพ์ URL ตรง\nเช่น /admin/users"] --> Page["Guard signedIn\n(ไม่มีสิทธิ์: ไป Login หรือ Dashboard)"]
    Page --> API["GET /api/admin/users"]
    API -->|ไม่ใช่ HRAdmin| F403["Backend ตอบกลับ 401 / 403"]
```

## การทำงานในโปรเจกต์นี้

[role-visible.directive.ts · L5–31](../../../frontend/src/app/shared/role-visible.directive.ts#L5-L31)

```ts
@Directive({
  selector: '[appRoleVisible]'
})
export class RoleVisibleDirective {
  private readonly templateRef = inject(TemplateRef<unknown>);
  private readonly viewContainerRef = inject(ViewContainerRef);
  private readonly authStore = inject(AuthStore);
  private hasView = false;

  readonly appRoleVisible = input.required<UserRole[]>();

  constructor() {
    effect(() => {
      const allowed = this.appRoleVisible();
      const role = this.authStore.role();
      const shouldShow = !!role && allowed.includes(role);

      if (shouldShow && !this.hasView) {
        this.viewContainerRef.createEmbeddedView(this.templateRef);
        this.hasView = true;
      } else if (!shouldShow && this.hasView) {
        this.viewContainerRef.clear();
        this.hasView = false;
      }
    });
  }
}
```

ด้วย `input.required<UserRole[]>()` และ `effect()` ส่วนของ Dashboard จะปรากฏทันทีที่ล็อกอินและหายทันทีที่ล็อกเอาต์โดยไม่ต้องสั่ง Change Detection เอง เมนูก็ทำงานแบบเดียวกันด้วย `computed()`

[app.routes.ts · L11–20](../../../frontend/src/app/app.routes.ts#L11-L20)

```ts
export const routes: Routes = [
  { path: 'auth/login', title: 'Sign in | Leave Management', component: LoginComponent },
  { path: 'auth/register', title: 'Create account | Leave Management', component: RegisterComponent },
  { path: 'dashboard', title: 'Dashboard | Leave Management', component: DashboardComponent, canActivate: [signedIn()] },
  { path: 'employee/leave', title: 'My leave | Leave Management', component: EmployeeLeaveComponent, canActivate: [signedIn('Employee', 'Manager')] },
  { path: 'manager/requests', title: 'Team requests | Leave Management', component: ManagerRequestsComponent, canActivate: [signedIn('Manager')] },
  // Its tabs are children: '', 'rules', 'reports', and 'system'
  { path: 'admin/users', loadComponent: () => import('./admin/admin-area.component').then((m) => m.AdminAreaComponent), canActivate: [signedIn('HRAdmin')] },
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  { path: '**', redirectTo: 'dashboard' }
];
```

ทั้ง 6 เส้นทางเป็น Standalone Component ที่โหลดแบบ Eager พร้อม Wildcard Fallback กลับไป `/dashboard` โดย `signedIn` (`core/signed-in.guard.ts`) จะลองใช้ Refresh Cookie ก่อนเมื่อยังไม่มีเซสชัน เช่น หลังรีโหลดหน้า

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **เข้า URL ตรง**: หากผู้ที่ยังไม่ล็อกอินพิมพ์ `/admin/users` Guard จะลองใช้ Refresh Cookie แล้วจึงเปิด `/auth/login` ส่วน Employee จะถูกพาไป `/dashboard` และหากมีใครข้าม Guard ไปได้ Backend ยังคงตอบ `401` หรือ `403 FORBIDDEN`
- **Bundle แบบ Eager**: เนื่องจากยังไม่ได้ใช้ `loadComponent` เพื่อ Lazy Load ทุกหน้าจอจึงถูกรวมอยู่ใน Bundle เริ่มต้น

## วิธีตรวจสอบ

```bash
cd frontend && npm run build
```

ผลลัพธ์ที่คาดหวัง: คำสั่ง Build ของ Angular 22 ผ่านเรียบร้อยโดยใช้ Standalone Components ทั้งหมดและไม่มี NgModule

หัวข้อที่เกี่ยวข้อง · [JWT และการกำหนดสิทธิ์ตามบทบาท](jwt-and-role-authorization.md) · [Angular Signals Stores](angular-signals-stores.md)

---

ก่อนหน้า · [Auth Interceptor และการแชร์คำขอ Refresh](auth-interceptor-and-refresh-sharing.md) · ถัดไป · [Optimistic UI และการกรองปฏิทิน](optimistic-ui-and-date-filtering.md)
