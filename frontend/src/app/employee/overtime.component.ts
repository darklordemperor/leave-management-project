import { Component, inject, OnInit, signal, viewChild } from '@angular/core';
import { FormBuilder, FormGroupDirective, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSnackBar } from '@angular/material/snack-bar';
import { I18nStore } from '../core/i18n.store';
import { OvertimeRequest } from '../core/models';
import { OvertimeStore } from '../core/overtime.store';
import { toDateOnly } from '../shared/date-only';
import { focusFirstError } from '../shared/focus-first-error';
import { LeaveStatusPipe } from '../shared/leave-status.pipe';
import { ListStateComponent } from '../shared/list-state.component';
import { ReadableDatesPipe } from '../shared/readable-dates.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

/** Asks for time off for overtime, and shows what is left of it. */
@Component({
  selector: 'app-overtime',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    LeaveStatusPipe,
    ListStateComponent,
    ReadableDatesPipe,
    TranslatePipe
  ],
  template: `
    <mat-card>
      <mat-card-header><h2 mat-card-title>{{ 'Time off for overtime' | t }}</h2></mat-card-header>
      <mat-card-content>
        @if (store.balance(); as balance) {
          <p class="muted">{{ 'Days left: {count}. Take them as compensatory leave.' | t: { count: balance.daysLeft } }}</p>
          @for (part of balance.expiring; track part.expiresOn) {
            <p class="muted">{{ 'Use {count} by {date}' | t: { count: part.days, date: (part.expiresOn | readableDates) } }}</p>
          }
        }
        <form [formGroup]="form" (ngSubmit)="ask($event)">
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Day of the overtime' | t }}</mat-label>
            <input matInput type="date" [max]="today" formControlName="workedOn" />
            <mat-error>{{ 'This is needed' | t }}</mat-error>
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Time off' | t }}</mat-label>
            <mat-select formControlName="days">
              <mat-option [value]="0.5">{{ 'Half a day' | t }}</mat-option>
              <mat-option [value]="1">{{ 'One day' | t }}</mat-option>
            </mat-select>
          </mat-form-field>
          <mat-form-field class="wide" appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'What the work was' | t }}</mat-label>
            <input matInput maxlength="1000" formControlName="reason" />
            <mat-error>{{ 'This is needed' | t }}</mat-error>
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="busy()">{{ 'Ask for time off' | t }}</button>
        </form>
        @for (request of requests(); track request.id) {
          @let status = request.status | leaveStatus;
          <div class="request">
            <div class="text">
              <strong>{{ request.workedOn | readableDates }} · {{ request.days }}&nbsp;{{ (request.days === 1 ? 'day' : 'days') | t }}</strong>
              <span class="muted">{{ request.reason }}</span>
              @if (request.rejectionReason) {
                <span class="rejection">{{ 'Why: {reason}' | t: { reason: request.rejectionReason } }}</span>
              }
              @if (request.status === 'Pending') {
                <button mat-button class="danger cancel" [disabled]="busy()" (click)="cancel(request)">{{ 'Cancel overtime request' | t }}</button>
              }
            </div>
            <span class="status-badge" [class]="status.cssClass">{{ status.label | t }}</span>
          </div>
        }
        @if (failed()) {
          <app-list-state failed (retry)="load()" />
        }
        @if (nextCursor() && !failed()) {
          <button mat-button [disabled]="busy()" (click)="loadMore()">{{ 'Load more' | t }}</button>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    form {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
      margin-bottom: 12px;
    }

    form mat-form-field {
      flex: 1 1 160px;
    }

    form .wide {
      flex: 1 1 100%;
    }

    .request {
      display: flex;
      align-items: center;
      gap: 16px;
      padding: 12px 0;
      border-top: 1px solid var(--mat-sys-outline-variant);
    }

    .text {
      display: grid;
      flex: 1;
      gap: 2px;
      min-width: 0;
      overflow-wrap: anywhere;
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
export class OvertimeComponent implements OnInit {
  private readonly i18n = inject(I18nStore);
  private readonly snackBar = inject(MatSnackBar);
  private readonly formDirective = viewChild.required(FormGroupDirective);
  readonly store = inject(OvertimeStore);

  readonly today = toDateOnly(new Date());
  readonly requests = signal<OvertimeRequest[]>([]);
  readonly nextCursor = signal<string | null>(null);
  readonly failed = signal(false);
  readonly busy = signal(false);
  readonly form = inject(FormBuilder).nonNullable.group({
    workedOn: ['', Validators.required],
    days: [1, Validators.required],
    reason: ['', [Validators.required, Validators.pattern(/\S/)]]
  });

  ngOnInit(): void {
    void this.load();
  }

  async load(): Promise<void> {
    this.failed.set(false);
    this.store.loadBalance().catch(() => undefined);
    try {
      const page = await this.store.fetchPage(false, null);
      this.requests.set(page.items);
      this.nextCursor.set(page.nextCursor);
    } catch {
      this.failed.set(true);
    }
  }

  async loadMore(): Promise<void> {
    this.busy.set(true);
    try {
      const page = await this.store.fetchPage(false, this.nextCursor());
      this.requests.update((requests) => [...requests, ...page.items]);
      this.nextCursor.set(page.nextCursor);
    } catch {
      this.failed.set(true);
    } finally {
      this.busy.set(false);
    }
  }

  async ask(event: Event): Promise<void> {
    if (this.form.invalid) {
      focusFirstError(event);
      return;
    }

    const { workedOn, days, reason } = this.form.getRawValue();
    this.busy.set(true);
    try {
      await this.store.ask({ workedOn, days, reason: reason.trim() });
      // Without this, the empty fields would be marked as wrong at once
      this.formDirective().resetForm();
      this.say(this.i18n.t('Overtime sent'));
      await this.load();
    } catch (error) {
      this.say(this.i18n.apiError(error, 'Something went wrong'));
    } finally {
      this.busy.set(false);
    }
  }

  async cancel({ id }: OvertimeRequest): Promise<void> {
    this.busy.set(true);
    try {
      await this.store.cancel(id);
      this.say(this.i18n.t('Request cancelled'));
    } catch (error) {
      this.say(this.i18n.apiError(error, 'Something went wrong'));
    }
    // Also after an error: most likely the manager was faster
    await this.load();
    this.busy.set(false);
  }

  private say(message: string): void {
    this.snackBar.open(message, this.i18n.t('Close'), { duration: 3000 });
  }
}
