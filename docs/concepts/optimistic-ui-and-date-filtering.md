# Optimistic UI and Date Filtering

[README](../../README.md#leave-limit-of-a-team) · [Guide](../concepts.md#step-2-submitting-and-editing-a-leave-request) · Frontend (Angular 22)

## How does the frontend disable full team days in the date picker and roll back failed approvals?

Two small UI details dramatically improve day-to-day usability:
1. When Suda picks vacation dates, she should see which days her team is already at capacity **before** clicking Submit—unless she switches the leave type to `Sick`, which is never capped.
2. When Somchai clicks **Approve** on a pending request, removing the row from his queue immediately makes the interface feel instantaneous—provided the row safely reappears if the server rejects it with `409 CONCURRENT_MODIFICATION`.

`EmployeeLeaveComponent` bridges the value of its Reactive Form into a signal via `toSignal()` to drive Angular Material's `[matDatepickerFilter]`. Meanwhile, `LeaveRequestStore.approveOptimistic()` snapshots the current list before removing the row and rolls back on any HTTP error.

```mermaid
flowchart LR
    subgraph Emp["Employee Date Picker"]
        LT["value of the form\n(toSignal)"] --> Lim["limited = computed(\ncountsForTeamLimit)"]
        Lim --> Filter["isFree = computed(\n!fullDays.has(day))"]
        Filter --> Cal["MatDatepicker\ngrays out full days"]
    end
    subgraph Mgr["Manager Optimistic Approve"]
        Click["Click Approve"] --> Remove["Remove row from signal\n(keep previous snapshot)"]
        Remove --> Patch["PATCH /approve?version=N"]
        Patch -->|200 OK| Done["Row stays removed"]
        Patch -->|409 / Error| Rollback["Restore previous snapshot +\nshow snackbar error"]
    end
```

## How the project implements it

[employee-leave.component.ts · L387–391](../../frontend/src/app/employee/employee-leave.component.ts#L387-L391)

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

Whenever `leaveType` changes between `Annual`/`Personal` and `Sick`—or `TeamStore.loadAvailability()` refreshes full days for the next 365 days—`isFree` recomputes and Angular Material immediately enables or grays out those calendar dates. After every submission (even a failed one), `submit()` calls `team.loadAvailability()` so newly full days appear right away.

[leave-request.store.ts · L89–102](../../frontend/src/app/core/leave-request.store.ts#L89-L102)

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

Sending `{ params: { version } }` connects the optimistic UI directly to PostgreSQL's `xmin` check on the backend. If the employee edited the request while the manager was viewing it, the server returns `409 CONCURRENT_MODIFICATION`, `approveOptimistic` restores `previous`, and `mapError` surfaces `"Please refresh and retry"`.

## What happens when it fails?

- **Race on a full day**: If a teammate takes the last slot after Suda loaded the calendar, `isFree` still allowed the click, so the backend's locked `TeamCalendar.FirstFullDay` check rejects it with `409 TEAM_DAY_FULL`. The frontend then reloads availability to gray out that day.
- **Dates beyond 365 days**: `TeamStore.loadAvailability()` only pre-fetches the next 365 days; dates further in the future are validated by the API on submission.

## What to check

```bash
cd frontend && npm test
```

Expected result: `employee-leave.component.spec.ts`, `leave-request.store.spec.ts`, and `date-only.spec.ts` pass.

Related · [Team Leave Limit](team-leave-limit.md) · [Optimistic Concurrency with xmin](optimistic-concurrency-xmin.md)

---

Previous · [Role Visibility and Routing](role-visibility-and-routing.md) · Next · [Nginx Proxy and Rate Limiting](nginx-proxy-and-rate-limiting.md)
