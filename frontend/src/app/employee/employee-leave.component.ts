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
import { LeaveRequestStore } from '../core/leave-request.store';
import { LeaveRequest, LeaveType } from '../core/models';
import { TeamStore } from '../core/team.store';
import { ConfirmDialogComponent, ConfirmDialogData } from '../shared/confirm-dialog.component';
import { countWorkingDays, formatPeriod, toDateOnly } from '../shared/date-only';
import { focusFirstError } from '../shared/focus-first-error';
import { LeaveRowComponent } from '../shared/leave-row.component';
import { ListStateComponent } from '../shared/list-state.component';
import { SkeletonComponent } from '../shared/skeleton.component';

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
            @for (request of store.currentRequests(); track request.id) {
              <app-leave-row [request]="request">
                @if (request.rejectionReason) {
                  <span class="rejection">Why: {{ request.rejectionReason }}</span>
                }
                @if (request.status === 'Pending') {
                  <button mat-button class="danger cancel" (click)="cancel(request)">Cancel request</button>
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
  `
})
export class EmployeeLeaveComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  private readonly formDirective = viewChild.required(FormGroupDirective);
  readonly store = inject(LeaveRequestStore);
  readonly team = inject(TeamStore);

  readonly form = this.fb.nonNullable.group({
    leaveType: ['Annual' as LeaveType, Validators.required],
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
    const { leaveType, startDate, endDate } = this.value();
    const left = this.team.availability();
    if (!left || !startDate || !endDate || toDateOnly(endDate) < toDateOnly(startDate)) {
      return null;
    }

    const count = countWorkingDays(startDate, endDate);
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

  ngOnInit(): void {
    void this.store.load();
    void this.team.loadAvailability().catch(() => undefined);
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
    const ok = await this.store.submit({
      leaveType: value.leaveType,
      startDate: toDateOnly(value.startDate),
      endDate: toDateOnly(value.endDate),
      reason: value.reason
    });

    // Also after an error: then a day may have become full
    await this.team.loadAvailability().catch(() => undefined);
    if (ok) {
      this.snackBar.open('Leave request sent', 'Close', { duration: 2500 });
      // Without this, the empty reason would be marked as wrong at once
      this.formDirective().resetForm({ ...value, reason: '' });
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
