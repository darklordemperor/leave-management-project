import { HttpClient } from '@angular/common/http';
import { Component, computed, inject, OnInit, viewChild } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, FormGroupDirective, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSnackBar } from '@angular/material/snack-bar';
import { firstValueFrom, map } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { LeaveRequestStore } from '../core/leave-request.store';
import { HalfDayPart, LeaveRequest, LeaveStatus, LeaveType } from '../core/models';
import { TeamStore } from '../core/team.store';
import { ConfirmDialogComponent, ConfirmDialogData } from '../shared/confirm-dialog.component';
import { countWorkingDays, formatPeriod, toDateOnly } from '../shared/date-only';
import { focusFirstError } from '../shared/focus-first-error';
import { LeaveRowComponent } from '../shared/leave-row.component';
import { ListStateComponent } from '../shared/list-state.component';
import { SkeletonComponent } from '../shared/skeleton.component';
import { EditLeaveDialogComponent, EditLeaveResult } from './edit-leave-dialog.component';

const days = (count: number) => `${count} ${count === 1 ? 'day' : 'days'}`;

@Component({
  selector: 'app-employee-leave',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatDatepickerModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    LeaveRowComponent,
    ListStateComponent,
    SkeletonComponent
  ],
  template: `
    <section class="content-layout single">
      <h1 class="page-title">My leave</h1>
      <div class="content-layout">
        <mat-card>
          <mat-card-header><h2 mat-card-title>New leave request</h2></mat-card-header>
          <mat-card-content>
            @if (team.availability(); as left) {
              <p class="muted">You have {{ left.annualDaysLeft }} annual and {{ left.sickDaysLeft }} sick days left. Weekends are free.</p>
            } @else if (team.availabilityLoading()) {
              <app-skeleton class="balance" width="85%" />
            }
            <form [formGroup]="form" (ngSubmit)="submit($event)">
              <mat-form-field appearance="outline">
                <mat-label>Leave type</mat-label>
                <mat-select formControlName="leaveType">
                  <mat-option value="Annual">Annual</mat-option>
                  <mat-option value="Sick">Sick</mat-option>
                  <mat-option value="Personal">Personal</mat-option>
                </mat-select>
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>Duration</mat-label>
                <mat-select formControlName="halfDay">
                  <mat-option value="Full">Full day(s)</mat-option>
                  <mat-option value="Morning">Half day (Morning)</mat-option>
                  <mat-option value="Afternoon">Half day (Afternoon)</mat-option>
                </mat-select>
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>Start date</mat-label>
                <input matInput [matDatepicker]="startPicker" [matDatepickerFilter]="isFree()" formControlName="startDate" />
                <mat-datepicker-toggle matIconSuffix [for]="startPicker"></mat-datepicker-toggle>
                <mat-datepicker #startPicker></mat-datepicker>
                @if (form.controls.startDate.hasError('required')) {
                  <mat-error>Pick a day, for example 7 Jan 2027</mat-error>
                }
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>End date</mat-label>
                <input
                  matInput
                  [matDatepicker]="endPicker"
                  [matDatepickerFilter]="isFree()"
                  [min]="value().startDate"
                  formControlName="endDate" />
                <mat-datepicker-toggle matIconSuffix [for]="endPicker"></mat-datepicker-toggle>
                <mat-datepicker #endPicker></mat-datepicker>
                @if (form.controls.endDate.hasError('required')) {
                  <mat-error>Pick a day, for example 8 Jan 2027</mat-error>
                } @else if (form.controls.endDate.hasError('matDatepickerMin')) {
                  <mat-error>The end is before the start</mat-error>
                }
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>Reason</mat-label>
                <textarea matInput rows="4" maxlength="1000" formControlName="reason"></textarea>
                <mat-hint align="end">{{ value().reason.length }} / 1000</mat-hint>
                <mat-error>Tell your manager why, in a few words</mat-error>
              </mat-form-field>
              @if (cost(); as cost) {
                <p class="cost" [class.too-much]="cost.tooMuch" aria-live="polite">{{ cost.text }}</p>
              } @else if (team.availabilityLoading()) {
                <app-skeleton height="44px" />
              }
              @if (dayIsFull()) {
                <p class="form-error">This day is full: too many people of your team are away. Please pick another one.</p>
              } @else if (limited() && team.fullDays().size > 0) {
                <p class="muted">Some days are gray because your team is full: at most {{ team.availability()?.maxAwayPerDay }} of your team can be away.</p>
              }
              @if (store.lastError()) {
                <p class="form-error" role="alert">{{ store.lastError() }}</p>
              }
              <button mat-flat-button type="submit" [disabled]="store.submitting()">
                {{ store.submitting() ? 'Sending…' : 'Send request' }}
              </button>
            </form>
          </mat-card-content>
        </mat-card>

        <mat-card>
          <mat-card-header><h2 mat-card-title>My requests</h2></mat-card-header>
          <mat-card-content>
            <div class="filters">
              <mat-form-field appearance="outline" subscriptSizing="dynamic">
                <mat-label>Status</mat-label>
                <mat-select [value]="statusFilter" (selectionChange)="setStatusFilter($event.value)">
                  <mat-option value="">All</mat-option>
                  <mat-option value="Pending">Pending</mat-option>
                  <mat-option value="Approved">Approved</mat-option>
                  <mat-option value="Rejected">Rejected</mat-option>
                  <mat-option value="Cancelled">Cancelled</mat-option>
                  <mat-option value="Expired">Expired</mat-option>
                </mat-select>
              </mat-form-field>
              <mat-form-field appearance="outline" subscriptSizing="dynamic">
                <mat-label>Type</mat-label>
                <mat-select [value]="typeFilter" (selectionChange)="setTypeFilter($event.value)">
                  <mat-option value="">All</mat-option>
                  <mat-option value="Annual">Annual</mat-option>
                  <mat-option value="Sick">Sick</mat-option>
                  <mat-option value="Personal">Personal</mat-option>
                </mat-select>
              </mat-form-field>
              <mat-form-field appearance="outline" subscriptSizing="dynamic">
                <mat-label>From</mat-label>
                <input matInput type="date" [value]="dateFromFilter" (change)="setDateFromFilter($any($event.target).value)" />
              </mat-form-field>
              <mat-form-field appearance="outline" subscriptSizing="dynamic">
                <mat-label>To</mat-label>
                <input matInput type="date" [value]="dateToFilter" (change)="setDateToFilter($any($event.target).value)" />
              </mat-form-field>
            </div>
            @for (request of store.currentRequests(); track request.id) {
              <app-leave-row [request]="request">
                @if (request.rejectionReason) {
                  <span class="rejection">Why: {{ request.rejectionReason }}</span>
                }
                @if (request.status === 'Pending') {
                  <div class="row-actions">
                    <button mat-button (click)="edit(request)">Edit</button>
                    <label mat-button class="attach-btn">
                      Attach
                      <input type="file" hidden accept=".pdf,.png,.jpg,.jpeg,.webp" (change)="uploadAttachment(request, $event)" />
                    </label>
                    <button mat-button class="danger cancel" (click)="cancel(request)">Cancel request</button>
                  </div>
                }
              </app-leave-row>
            }
            <app-list-state
              [loading]="store.loading()"
              [loadingMore]="store.loadingMore()"
              [failed]="store.loadFailed()"
              [empty]="store.currentRequests().length === 0"
              icon="event_note"
              text="No requests yet. Your first one will show up here."
              (retry)="store.load()" />
            @if (store.nextCursor() && !store.loadingMore()) {
              <button mat-button (click)="store.loadMore()">Load more</button>
            }
          </mat-card-content>
        </mat-card>
      </div>
    </section>
  `,
  styles: `
    mat-card {
      align-self: start;
    }

    .balance {
      margin: 3px 0 17px;
    }

    .cost {
      margin: 0;
      padding: 12px 16px;
      border-radius: 8px;
      background: var(--mat-sys-primary-container);
      color: var(--mat-sys-on-primary-container);
    }

    .too-much {
      background: var(--mat-sys-error-container);
      color: var(--mat-sys-on-error-container);
    }

    .rejection {
      color: var(--mat-sys-error);
    }

    .cancel {
      justify-self: start;
      margin-left: -12px;
    }

    .filters {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      margin-bottom: 12px;
    }

    .filters mat-form-field {
      flex: 1 1 140px;
    }
  `
})
export class EmployeeLeaveComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  private readonly formDirective = viewChild.required(FormGroupDirective);
  readonly store = inject(LeaveRequestStore);
  readonly team = inject(TeamStore);

  readonly form = this.fb.nonNullable.group({
    leaveType: ['Annual' as LeaveType, Validators.required],
    halfDay: ['Full' as HalfDayPart, Validators.required],
    startDate: [new Date(), Validators.required],
    endDate: [new Date(), Validators.required],
    reason: ['', Validators.required]
  });
  /** A date is null while its text is not a date. */
  readonly value = toSignal(
    this.form.valueChanges.pipe(map(() => this.form.getRawValue())),
    { initialValue: this.form.getRawValue() }
  );

  /** Nobody plans to be sick, so the limit of the team does not apply then. */
  readonly limited = computed(() => this.value().leaveType !== 'Sick');
  /** The API checks again, because somebody else can be faster. */
  readonly isFree = computed(() => {
    const full = this.limited() ? this.team.fullDays() : new Set<string>();
    return (day: Date | null) => !day || !full.has(toDateOnly(day));
  });
  /** What the request would take from the balance. Only for information: the API decides. */
  readonly cost = computed(() => {
    const { leaveType, halfDay, startDate, endDate } = this.value();
    const left = this.team.availability();
    const effectiveEnd = halfDay === 'Full' ? endDate : startDate;
    if (!left || !startDate || !effectiveEnd || toDateOnly(effectiveEnd) < toDateOnly(startDate)) {
      return null;
    }

    const baseDays = countWorkingDays(startDate, effectiveEnd, this.team.holidays());
    const count = halfDay === 'Full' ? baseDays : (baseDays > 0 ? 0.5 : 0);
    if (leaveType === 'Personal') {
      return { tooMuch: false, text: `This is ${days(count)}. Personal leave does not use your balance.` };
    }

    const type = leaveType.toLowerCase();
    const balance = leaveType === 'Annual' ? left.annualDaysLeft : left.sickDaysLeft;
    return count > balance
      ? { tooMuch: true, text: `This costs ${days(count)}, but you have only ${balance} ${type} left.` }
      : { tooMuch: false, text: `This costs ${days(count)}. You keep ${balance - count} ${type} ${balance - count === 1 ? 'day' : 'days'}.` };
  });

  constructor() {
    const { startDate, endDate } = this.form.controls;
    startDate.valueChanges.pipe(takeUntilDestroyed()).subscribe((start) => {
      if (start && endDate.value && toDateOnly(endDate.value) < toDateOnly(start)) {
        endDate.setValue(start);
      }
    });
  }

  statusFilter: LeaveStatus | '' = '';
  typeFilter: LeaveType | '' = '';
  dateFromFilter = '';
  dateToFilter = '';

  ngOnInit(): void {
    void this.reloadList();
    void this.team.loadAvailability().catch(() => undefined);
  }

  setStatusFilter(value: LeaveStatus | ''): void {
    this.statusFilter = value;
    void this.reloadList();
  }

  setTypeFilter(value: LeaveType | ''): void {
    this.typeFilter = value;
    void this.reloadList();
  }

  setDateFromFilter(value: string): void {
    this.dateFromFilter = value;
    void this.reloadList();
  }

  setDateToFilter(value: string): void {
    this.dateToFilter = value;
    void this.reloadList();
  }

  reloadList(): Promise<void> {
    const params: Record<string, string> = {};
    if (this.statusFilter) {
      params['status'] = this.statusFilter;
    }
    if (this.typeFilter) {
      params['leaveType'] = this.typeFilter;
    }
    if (this.dateFromFilter) {
      params['dateFrom'] = this.dateFromFilter;
    }
    if (this.dateToFilter) {
      params['dateTo'] = this.dateToFilter;
    }
    return this.store.load(params);
  }

  dayIsFull(): boolean {
    const { startDate, endDate } = this.form.controls;
    return [startDate, endDate].some((control) => control.hasError('matDatepickerFilter'));
  }

  async submit(event: Event): Promise<void> {
    if (this.store.submitting()) {
      return;
    }

    if (this.form.invalid) {
      focusFirstError(event);
      return;
    }

    const value = this.form.getRawValue();
    const startDate = toDateOnly(value.startDate);
    const ok = await this.store.submit({
      leaveType: value.leaveType,
      startDate,
      endDate: value.halfDay === 'Full' ? toDateOnly(value.endDate) : startDate,
      reason: value.reason,
      halfDay: value.halfDay
    });

    // Also after an error: then a day may have become full
    await this.team.loadAvailability().catch(() => undefined);
    if (ok) {
      this.snackBar.open('Leave request sent', 'Close', { duration: 2500 });
      // Without this, the empty reason would be marked as wrong at once
      this.formDirective().resetForm({ ...value, reason: '' });
    }
  }

  async edit(request: LeaveRequest): Promise<void> {
    const updated = await firstValueFrom(
      this.dialog.open<EditLeaveDialogComponent, LeaveRequest, EditLeaveResult>(EditLeaveDialogComponent, {
        data: request,
        width: '480px'
      }).afterClosed()
    );
    if (!updated) {
      return;
    }

    const error = await this.store.update(request.id, updated);
    this.snackBar.open(error ?? 'Leave request updated', 'Close', { duration: 2500 });
    if (error) {
      void this.reloadList();
    }
    await this.team.loadAvailability().catch(() => undefined);
  }

  async uploadAttachment(request: LeaveRequest, event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) {
      return;
    }

    const body = new FormData();
    body.append('file', file);
    try {
      await firstValueFrom(this.http.post(`${API_BASE_URL}/api/leave-requests/${request.id}/attachments`, body));
      this.snackBar.open(`Attached ${file.name}`, 'Close', { duration: 2500 });
    } catch {
      this.snackBar.open('Attachment upload failed (PDF/PNG/JPEG/WebP up to 5 MB)', 'Close', { duration: 3000 });
    }
  }

  async cancel(request: LeaveRequest): Promise<void> {
    const data: ConfirmDialogData = {
      title: 'Cancel this request?',
      text: `${request.leaveType} leave, ${formatPeriod(request.startDate, request.endDate)}.${request.leaveType === 'Personal' ? '' : ' You get the days back.'}`,
      confirm: 'Cancel request',
      dismiss: 'Keep it'
    };
    if (!(await firstValueFrom(this.dialog.open(ConfirmDialogComponent, { data }).afterClosed()))) {
      return;
    }

    const error = await this.store.cancel(request);
    this.snackBar.open(error ?? 'Request cancelled', 'Close', { duration: 2500 });
    if (error) {
      // Most likely the manager was faster
      void this.store.load();
    }
    await this.team.loadAvailability().catch(() => undefined);
  }
}
