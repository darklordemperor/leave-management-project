import { KeyValuePipe } from '@angular/common';
import { Component, computed, inject, OnInit, signal, viewChild } from '@angular/core';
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
import { RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { LeaveDraftStore } from '../core/leave-draft.store';
import { LeaveRequestStore } from '../core/leave-request.store';
import { I18nStore } from '../core/i18n.store';
import { LeaveTypeStore } from '../core/leave-type.store';
import { BlockedPeriod, HalfDayPart, LeaveDraft, LeaveRequest, LeaveStatus, LeaveType, LeaveYearBalance } from '../core/models';
import { OvertimeStore } from '../core/overtime.store';
import { TeamStore } from '../core/team.store';
import { AttachmentsDialogComponent, AttachmentsDialogData } from '../shared/attachments-dialog.component';
import { CommentsDialogComponent } from '../shared/comments-dialog.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../shared/confirm-dialog.component';
import { countWorkingDays, formatPeriod, toDateOnly } from '../shared/date-only';
import { focusFirstError } from '../shared/focus-first-error';
import { LeavePeriodPipe } from '../shared/leave-period.pipe';
import { LeaveRowComponent } from '../shared/leave-row.component';
import { ListStateComponent } from '../shared/list-state.component';
import { ReadableDatesPipe } from '../shared/readable-dates.pipe';
import { SkeletonComponent } from '../shared/skeleton.component';
import { EditLeaveData, EditLeaveDialogComponent, EditLeaveResult } from './edit-leave-dialog.component';
import { OvertimeComponent } from './overtime.component';
import { RequestCancellationDialogComponent } from './request-cancellation-dialog.component';
import { LeaveTypeNamePipe } from '../shared/leave-type-name.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

@Component({
  selector: 'app-employee-leave',
  imports: [
    KeyValuePipe,
    RouterLink,
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatDatepickerModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    LeavePeriodPipe,
    LeaveRowComponent,
    ListStateComponent,
    OvertimeComponent,
    ReadableDatesPipe,
    SkeletonComponent,
    LeaveTypeNamePipe,
    TranslatePipe
  ],
  template: `
    <section class="content-layout single">
      <h1 class="page-title">{{ 'My leave' | t }}</h1>
      <div class="content-layout">
        <mat-card>
          <mat-card-header><h2 mat-card-title>{{ 'New leave request' | t }}</h2></mat-card-header>
          <mat-card-content>
            @if (team.availability(); as left) {
              <p class="muted">{{ 'You have {annual} annual and {sick} sick days left. Only your working days count.' | t: { annual: left.annualDaysLeft, sick: left.sickDaysLeft } }}</p>
              @if (left.carriedOverDaysLeft) {
                <p class="muted">
                  @if (left.carryOverExpiresOn) {
                    {{ '{count} of the annual days are from last year and are used first. They expire after {date}.' | t: { count: left.carriedOverDaysLeft, date: (left.carryOverExpiresOn | readableDates) } }}
                  } @else {
                    {{ '{count} of the annual days are from last year and are used first.' | t: { count: left.carriedOverDaysLeft } }}
                  }
                </p>
              }
              @if (left.lastWorkingDay) {
                <p class="muted">{{ 'Your last working day is {date}.' | t: { date: (left.lastWorkingDay | readableDates) } }}</p>
              }
              @for (other of left.otherDaysLeft ?? {} | keyvalue; track other.key) {
                <p class="muted">{{ '{type}: {count} days left.' | t: { type: (other.key | leaveType), count: other.value } }}</p>
              }
              @for (next of left.upcomingYears ?? []; track next.year) {
                <p class="muted">{{ 'For leave in {year}: {annual} annual and {sick} sick days.' | t: { year: next.year, annual: next.annualDaysLeft, sick: next.sickDaysLeft } }}</p>
              }
              <a mat-button class="history" routerLink="/leave/history">{{ 'Leave balance history' | t }}</a>
            } @else if (team.availabilityLoading()) {
              <app-skeleton class="balance" width="85%" />
            }
            <form [formGroup]="form" (ngSubmit)="submit($event)">
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Leave type' | t }}</mat-label>
                <mat-select formControlName="leaveType">
                  @for (type of leaveTypes.active(); track type.name) {
                    <mat-option [value]="type.name">{{ type.name | leaveType }}</mat-option>
                  }
                </mat-select>
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Duration' | t }}</mat-label>
                <mat-select formControlName="halfDay">
                  <mat-option value="Full">{{ 'Full day(s)' | t }}</mat-option>
                  <mat-option value="Morning">{{ 'Half day (Morning)' | t }}</mat-option>
                  <mat-option value="Afternoon">{{ 'Half day (Afternoon)' | t }}</mat-option>
                </mat-select>
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Start date' | t }}</mat-label>
                <input matInput [matDatepicker]="startPicker" [matDatepickerFilter]="isFree()" formControlName="startDate" />
                <mat-datepicker-toggle matIconSuffix [for]="startPicker"></mat-datepicker-toggle>
                <mat-datepicker #startPicker></mat-datepicker>
                @if (form.controls.startDate.hasError('required')) {
                  <mat-error>{{ 'Pick a day, for example {day}' | t: { day: ('2027-01-07' | readableDates) } }}</mat-error>
                }
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>{{ 'End date' | t }}</mat-label>
                <input
                  matInput
                  [matDatepicker]="endPicker"
                  [matDatepickerFilter]="isFree()"
                  [min]="value().startDate"
                  formControlName="endDate" />
                <mat-datepicker-toggle matIconSuffix [for]="endPicker"></mat-datepicker-toggle>
                <mat-datepicker #endPicker></mat-datepicker>
                @if (form.controls.endDate.hasError('required')) {
                  <mat-error>{{ 'Pick a day, for example {day}' | t: { day: ('2027-01-08' | readableDates) } }}</mat-error>
                } @else if (form.controls.endDate.hasError('matDatepickerMin')) {
                  <mat-error>{{ 'The end is before the start' | t }}</mat-error>
                }
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Reason' | t }}</mat-label>
                <textarea matInput rows="4" maxlength="1000" formControlName="reason"></textarea>
                <mat-hint align="end">{{ value().reason.length }} / 1000</mat-hint>
                <mat-error>{{ 'Say why, in a few words' | t }}</mat-error>
              </mat-form-field>
              @if (cost(); as cost) {
                <p class="cost" [class.too-much]="cost.tooMuch" aria-live="polite">{{ cost.text }}</p>
              } @else if (team.availabilityLoading()) {
                <app-skeleton height="44px" />
              }
              @if (blocked(); as period) {
                <p class="form-error">{{ 'No leave is possible on {period}: {reason}' | t: { period: (period | leavePeriod), reason: period.reason } }}</p>
              } @else if (dayIsFull()) {
                <p class="form-error">{{ 'This day is full: too many people of your team are away. Please pick another one.' | t }}</p>
              } @else if (limited() && team.fullDays().size > 0) {
                <p class="muted">{{ 'Some days are gray because your team is full: at most {max} of your team can be away.' | t: { max: team.availability()?.maxAwayPerDay } }}</p>
              }
              @if (limited() && !blocked()) {
                @for (period of team.blockedPeriods(); track period.id) {
                  <p class="muted">{{ 'No leave is possible on {period}: {reason}' | t: { period: (period | leavePeriod), reason: period.reason } }}</p>
                }
              }
              @if (store.lastError()) {
                <p class="form-error" role="alert">{{ store.lastError() }}</p>
              }
              <button mat-flat-button type="submit" [disabled]="store.submitting()">
                {{ (store.submitting() ? 'Sending…' : 'Send request') | t }}
              </button>
              <button mat-stroked-button type="button" [disabled]="store.submitting() || savingDraft()" (click)="saveDraft()">
                {{ (draftId() ? 'Save draft' : 'Save as draft') | t }}
              </button>
              @if (draftId()) {
                <button mat-button type="button" (click)="closeDraft()">{{ 'Start a new request' | t }}</button>
              }
            </form>
          </mat-card-content>
        </mat-card>

        <div class="lists">
          @if (drafts.drafts().length > 0) {
            <mat-card>
              <mat-card-header><h2 mat-card-title>{{ 'Drafts' | t }}</h2></mat-card-header>
              <mat-card-content>
                <p class="muted">{{ 'Only you see them, and they take no days.' | t }}</p>
                <ul class="drafts">
                  @for (draft of drafts.drafts(); track draft.id) {
                    <li [class.open]="draft.id === draftId()">
                      <span>
                        <strong>{{ draft.leaveType ? (draft.leaveType | leaveType) : ('No type yet' | t) }}</strong>
                        {{ period(draft) }}
                        @if (draft.reason) {
                          <br /><span class="muted">{{ draft.reason }}</span>
                        }
                      </span>
                      <span class="draft-actions">
                        <button mat-button (click)="openDraft(draft)">{{ 'Open' | t }}</button>
                        <button mat-button class="danger" (click)="deleteDraft(draft)">{{ 'Delete' | t }}</button>
                      </span>
                    </li>
                  }
                </ul>
              </mat-card-content>
            </mat-card>
          }
          <mat-card>
            <mat-card-header><h2 mat-card-title>{{ 'My requests' | t }}</h2></mat-card-header>
            <mat-card-content>
              <div class="filters">
                <mat-form-field appearance="outline" subscriptSizing="dynamic">
                  <mat-label>{{ 'Status' | t }}</mat-label>
                  <mat-select [value]="statusFilter" (selectionChange)="setStatusFilter($event.value)">
                    <mat-option value="">{{ 'All' | t }}</mat-option>
                    <mat-option value="Pending">{{ 'Pending' | t }}</mat-option>
                    <mat-option value="Approved">{{ 'Approved' | t }}</mat-option>
                    <mat-option value="Rejected">{{ 'Rejected' | t }}</mat-option>
                    <mat-option value="Cancelled">{{ 'Cancelled' | t }}</mat-option>
                    <mat-option value="Expired">{{ 'Expired' | t }}</mat-option>
                  </mat-select>
                </mat-form-field>
                <mat-form-field appearance="outline" subscriptSizing="dynamic">
                  <mat-label>{{ 'Type' | t }}</mat-label>
                  <mat-select [value]="typeFilter" (selectionChange)="setTypeFilter($event.value)">
                    <mat-option value="">{{ 'All' | t }}</mat-option>
                    @for (type of leaveTypes.types(); track type.name) {
                      <mat-option [value]="type.name">{{ type.name | leaveType }}</mat-option>
                    }
                  </mat-select>
                </mat-form-field>
                <mat-form-field appearance="outline" subscriptSizing="dynamic">
                  <mat-label>{{ 'From' | t }}</mat-label>
                  <input matInput type="date" [value]="dateFromFilter" (change)="setDateFromFilter($any($event.target).value)" />
                </mat-form-field>
                <mat-form-field appearance="outline" subscriptSizing="dynamic">
                  <mat-label>{{ 'To' | t }}</mat-label>
                  <input matInput type="date" [value]="dateToFilter" (change)="setDateToFilter($any($event.target).value)" />
                </mat-form-field>
              </div>
              @for (request of store.currentRequests(); track request.id) {
                <app-leave-row [request]="request">
                  @if (request.rejectionReason) {
                    <span class="rejection">{{ 'Why: {reason}' | t: { reason: request.rejectionReason } }}</span>
                  }
                  @if (request.status === 'Pending' && request.attachmentRequired && !request.attachmentCount) {
                    <span class="needs-file">{{ 'Needs a file before it can be approved' | t }}</span>
                  }
                  @if (request.cancellationRequestedAt) {
                    <span class="muted">{{ 'You asked to cancel this leave.' | t }}</span>
                  }
                  <div class="row-actions">
                    @if (request.status === 'Pending') {
                      <button mat-button (click)="edit(request)">{{ 'Edit' | t }}</button>
                    }
                    @if (request.status === 'Pending' || request.attachmentCount) {
                      <button mat-button (click)="openFiles(request)">{{ 'Files ({count})' | t: { count: request.attachmentCount ?? 0 } }}</button>
                    }
                    <button mat-button (click)="openComments(request)">{{ 'Comments ({count})' | t: { count: request.commentCount ?? 0 } }}</button>
                    @if (canAskToCancel(request)) {
                      <button mat-button class="danger cancel" (click)="askToCancel(request)">{{ 'Ask to cancel' | t }}</button>
                    }
                    @if (request.status === 'Pending') {
                      <button mat-button class="danger cancel" (click)="cancel(request)">{{ 'Cancel request' | t }}</button>
                    }
                  </div>
                </app-leave-row>
              }
              <app-list-state
                [loading]="store.loading()"
                [loadingMore]="store.loadingMore()"
                [failed]="store.loadFailed()"
                [empty]="store.currentRequests().length === 0"
                icon="event_note"
                [text]="'No requests yet. Your first one will show up here.' | t"
                (retry)="reloadList()" />
              @if (store.nextCursor() && !store.loadingMore()) {
                <button mat-button (click)="store.loadMore()">{{ 'Load more' | t }}</button>
              }
            </mat-card-content>
          </mat-card>
          <app-overtime />
        </div>
      </div>
    </section>
  `,
  styles: `
    mat-card {
      align-self: start;
    }

    .lists {
      display: grid;
      gap: 24px;
      align-content: start;
      min-width: 0;
    }

    .drafts {
      display: grid;
      gap: 8px;
      margin: 0;
      padding: 0;
      list-style: none;
    }

    .drafts li {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: 4px 12px;
      padding: 8px 12px;
      overflow-wrap: anywhere;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 8px;
    }

    .drafts .open {
      border-color: var(--mat-sys-primary);
    }

    .balance {
      margin: 3px 0 17px;
    }

    .history {
      margin: -8px 0 8px -12px;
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

    .rejection,
    .needs-file {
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
  private readonly i18n = inject(I18nStore);
  private readonly fb = inject(FormBuilder);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  private readonly formDirective = viewChild.required(FormGroupDirective);
  readonly store = inject(LeaveRequestStore);
  readonly team = inject(TeamStore);
  readonly leaveTypes = inject(LeaveTypeStore);
  private readonly overtime = inject(OvertimeStore);
  readonly drafts = inject(LeaveDraftStore);

  /** The draft in the form, or null for a new request. */
  readonly draftId = signal<string | null>(null);
  readonly savingDraft = signal(false);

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

  /** Some types take no place of the team limit, such as sick leave, which nobody plans. */
  readonly limited = computed(() => this.leaveTypes.find(this.value().leaveType)?.countsForTeamLimit !== false);
  /** The API checks again, because somebody else can be faster. */
  readonly isFree = computed(() => {
    const full = this.limited() ? this.team.fullDays() : new Set<string>();
    const periods = this.limited() ? this.team.blockedPeriods() : [];
    return (day: Date | null) => !day || (!full.has(toDateOnly(day)) && !periods.some((period) => this.hasBlockedDay(period, day, day)));
  });
  /** The first period without leave in which the request has a working day. */
  readonly blocked = computed(() => {
    const { halfDay, startDate, endDate } = this.value();
    const end = halfDay === 'Full' ? endDate : startDate;
    return startDate && end && this.limited()
      ? this.team.blockedPeriods().find((period) => this.hasBlockedDay(period, startDate, end))
      : undefined;
  });
  /** What the request would take from the balance. Only for information: the API decides. */
  readonly cost = computed(() => {
    const { leaveType, halfDay, startDate, endDate } = this.value();
    const left = this.team.availability();
    const effectiveEnd = halfDay === 'Full' ? endDate : startDate;
    if (!left || !startDate || !effectiveEnd || toDateOnly(effectiveEnd) < toDateOnly(startDate)) {
      return null;
    }

    // Somebody may still be typing the year, and the API allows no such period
    if (effectiveEnd.getFullYear() - startDate.getFullYear() > 5) {
      return null;
    }

    const baseDays = countWorkingDays(startDate, effectiveEnd, this.team.holidays(), this.team.workingDays());
    const count = halfDay === 'Full' ? baseDays : (baseDays > 0 ? 0.5 : 0);
    const days = this.i18n.t(count === 1 ? '{count} day' : '{count} days', { count });
    if (leaveType === 'Compensatory') {
      // Each of them has its own last day
      const usable = (this.overtime.balance()?.expiring ?? [])
        .filter((part) => part.expiresOn >= toDateOnly(effectiveEnd))
        .reduce((sum, part) => sum + part.days, 0);
      return {
        tooMuch: count > usable,
        text: count > usable
          ? this.i18n.t('This costs {days}, but for these dates you have only {left} days off for overtime.', { days, left: usable })
          : this.i18n.t('This costs {days}. You keep {left} days off for overtime.', { days, left: usable - count })
      };
    }

    const balanceOf = (of: Pick<LeaveYearBalance, 'annualDaysLeft' | 'sickDaysLeft'> & { otherDaysLeft?: Record<string, number> | null }) =>
      ({ ...of.otherDaysLeft, Annual: of.annualDaysLeft, Sick: of.sickDaysLeft })[leaveType];
    if (balanceOf(left) === undefined) {
      return {
        tooMuch: false,
        text: this.i18n.t('This is {days}. {type} leave does not use your balance.', { days, type: this.i18n.leaveType(leaveType) })
      };
    }

    // In the middle of a sentence. The Thai one has the word for leave already
    const type = this.i18n.leaveType(leaveType).toLowerCase().replace(/^ลา/, '');
    const ownYears = new Map((left.upcomingYears ?? []).map((year) => [year.year, year]));
    const costs = new Map<number | null, number>();
    for (let year = startDate.getFullYear(); year <= effectiveEnd.getFullYear(); year++) {
      const from = year === startDate.getFullYear() ? startDate : new Date(year, 0, 1);
      const to = year === effectiveEnd.getFullYear() ? effectiveEnd : new Date(year, 11, 31);
      const used = halfDay === 'Full' ? countWorkingDays(from, to, this.team.holidays(), this.team.workingDays()) : count;
      // The current balance pays for every year that is not listed
      const payer = ownYears.has(year) ? year : null;
      costs.set(payer, (costs.get(payer) ?? 0) + used);
    }

    const parts = [...costs].filter(([, used]) => used > 0 || costs.size === 1).map(([year, used]) => {
      const balance = balanceOf(year === null ? left : ownYears.get(year)!) ?? 0;
      const usedDays = this.i18n.t(used === 1 ? '{count} day' : '{count} days', { count: used });
      const cost = year === null ? usedDays : this.i18n.t('{days} of {year}', { days: usedDays, year });
      return used > balance
        ? { tooMuch: true, text: this.i18n.t('This costs {days}, but you have only {left} {type} left.', { days: cost, left: balance, type }) }
        : { tooMuch: false, text: this.i18n.t(
            balance - used === 1 ? 'This costs {days}. You keep {left} {type} day.' : 'This costs {days}. You keep {left} {type} days.',
            { days: cost, left: balance - used, type }) };
    });
    return { tooMuch: parts.some((part) => part.tooMuch), text: parts.map((part) => part.text).join(' ') };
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
    void this.team.loadBlockedPeriods().catch(() => undefined);
    void this.drafts.load().catch(() => undefined);
  }

  private hasBlockedDay(period: BlockedPeriod, start: Date, end: Date): boolean {
    const from = new Date(Math.max(start.getTime(), new Date(`${period.startDate}T00:00:00`).getTime()));
    const to = new Date(Math.min(end.getTime(), new Date(`${period.endDate}T00:00:00`).getTime()));
    return countWorkingDays(from, to, this.team.holidays(), this.team.workingDays()) > 0;
  }

  /** After a request came, changed, or went. */
  private async loadBalances(): Promise<void> {
    await Promise.all([this.team.loadAvailability(), this.overtime.loadBalance()]).catch(() => undefined);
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
    // Managers see their team without it
    const params: Record<string, string> = { own: 'true' };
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
      halfDay: value.halfDay,
      // The API deletes the draft together with sending the request
      ...(this.draftId() && { draftId: this.draftId()! })
    });

    // Also after an error: then a day may have become full
    await this.loadBalances();
    if (ok) {
      this.snackBar.open(this.i18n.t('Leave request sent'), this.i18n.t('Close'), { duration: 2500 });
      // Without this, the empty reason would be marked as wrong at once
      this.formDirective().resetForm({ ...value, reason: '' });
      if (this.draftId()) {
        this.draftId.set(null);
        await this.drafts.load().catch(() => undefined);
      }
    }
  }

  async saveDraft(): Promise<void> {
    const { leaveType, halfDay, startDate, endDate, reason } = this.form.getRawValue();
    const day = (date: Date | null) => (date ? toDateOnly(date) : null);
    this.savingDraft.set(true);
    try {
      await this.drafts.save(this.draftId(), {
        leaveType, halfDay, reason, startDate: day(startDate), endDate: day(halfDay === 'Full' ? endDate : startDate)
      });
      this.closeDraft();
      this.snackBar.open(this.i18n.t('Draft saved'), this.i18n.t('Close'), { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Something went wrong'), this.i18n.t('Close'), { duration: 4000 });
    } finally {
      this.savingDraft.set(false);
    }
  }

  openDraft(draft: LeaveDraft): void {
    const day = (text?: string | null) => (text ? new Date(`${text}T00:00:00`) : new Date());
    const start = day(draft.startDate);
    this.draftId.set(draft.id);
    this.formDirective().resetForm({
      // HR may have hidden the type meanwhile
      leaveType: this.leaveTypes.active().some((type) => type.name === draft.leaveType) ? draft.leaveType! : 'Annual',
      halfDay: draft.halfDay,
      startDate: start,
      endDate: draft.endDate ? day(draft.endDate) : start,
      reason: draft.reason
    });
  }

  closeDraft(): void {
    this.draftId.set(null);
    this.formDirective().resetForm({ ...this.form.getRawValue(), reason: '' });
  }

  async deleteDraft(draft: LeaveDraft): Promise<void> {
    try {
      await this.drafts.remove(draft.id);
      if (this.draftId() === draft.id) {
        // What is in the form can still be sent
        this.draftId.set(null);
      }
      this.snackBar.open(this.i18n.t('Draft deleted'), this.i18n.t('Close'), { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Something went wrong'), this.i18n.t('Close'), { duration: 4000 });
    }
  }

  period({ startDate, endDate }: LeaveDraft): string {
    return startDate ? formatPeriod(startDate, endDate ?? startDate, this.i18n.lang()) : this.i18n.t('No days yet');
  }

  async edit(request: LeaveRequest): Promise<void> {
    const updated = await firstValueFrom(
      this.dialog.open<EditLeaveDialogComponent, EditLeaveData, EditLeaveResult>(EditLeaveDialogComponent, {
        data: { request },
        width: '480px'
      }).afterClosed()
    );
    if (!updated) {
      return;
    }

    const error = await this.store.update(request.id, updated);
    this.snackBar.open(error ?? this.i18n.t('Leave request updated'), this.i18n.t('Close'), { duration: 2500 });
    if (error) {
      void this.reloadList();
    }
    await this.loadBalances();
  }

  openComments(request: LeaveRequest): void {
    this.dialog.open(CommentsDialogComponent, { data: request, width: '520px' });
  }

  openFiles(request: LeaveRequest): void {
    const data: AttachmentsDialogData = { request, own: true };
    this.dialog.open(AttachmentsDialogComponent, { data, width: '520px' });
  }

  /** Once approved leave has started, it stays. */
  canAskToCancel(request: LeaveRequest): boolean {
    return request.status === 'Approved' && !request.cancellationRequestedAt && request.startDate > toDateOnly(new Date());
  }

  async askToCancel(request: LeaveRequest): Promise<void> {
    const reason = await firstValueFrom(
      this.dialog.open<RequestCancellationDialogComponent, LeaveRequest, string>(
        RequestCancellationDialogComponent, { data: request, width: '480px' }).afterClosed()
    );
    if (!reason) {
      return;
    }

    const error = await this.store.requestCancellation(request, reason);
    this.snackBar.open(error ?? this.i18n.t('Your request to cancel was sent'), this.i18n.t('Close'), { duration: 2500 });
  }

  async cancel(request: LeaveRequest): Promise<void> {
    const data: ConfirmDialogData = {
      title: this.i18n.t('Cancel this request?'),
      text: this.i18n.t(
        request.leaveType !== 'Compensatory' && this.leaveTypes.find(request.leaveType)?.defaultDays === null ? '{type} leave, {period}.' : '{type} leave, {period}. You get the days back.',
        { type: this.i18n.leaveType(request.leaveType), period: formatPeriod(request.startDate, request.endDate, this.i18n.lang()) }),
      confirm: this.i18n.t('Cancel request'),
      dismiss: this.i18n.t('Keep it')
    };
    if (!(await firstValueFrom(this.dialog.open(ConfirmDialogComponent, { data }).afterClosed()))) {
      return;
    }

    const error = await this.store.cancel(request);
    this.snackBar.open(error ?? this.i18n.t('Request cancelled'), this.i18n.t('Close'), { duration: 2500 });
    if (error) {
      // Most likely the manager was faster
      void this.reloadList();
    }
    await this.loadBalances();
  }
}
