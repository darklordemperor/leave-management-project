import { Component, computed, inject, OnInit } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSnackBar, MatSnackBarModule } from '@angular/material/snack-bar';
import { LeaveRequestStore } from '../core/leave-request.store';
import { LeaveType } from '../core/models';
import { toDateOnly } from '../shared/date-only';
import { DaysCountPipe } from '../shared/days-count.pipe';
import { LeaveStatusPipe } from '../shared/leave-status.pipe';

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
    MatSnackBarModule,
    DaysCountPipe,
    LeaveStatusPipe
  ],
  template: `
    <section class="content-layout">
      <mat-card>
        <mat-card-title>New leave request</mat-card-title>
        <mat-card-content>
          <form [formGroup]="form" (ngSubmit)="submit()">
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
              <input matInput [matDatepicker]="startPicker" formControlName="startDate" />
              <mat-datepicker-toggle matIconSuffix [for]="startPicker"></mat-datepicker-toggle>
              <mat-datepicker #startPicker></mat-datepicker>
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label>End date</mat-label>
              <input matInput [matDatepicker]="endPicker" formControlName="endDate" />
              <mat-datepicker-toggle matIconSuffix [for]="endPicker"></mat-datepicker-toggle>
              <mat-datepicker #endPicker></mat-datepicker>
              @if (form.hasError('dateRange')) {
                <mat-error>End date must be after start date</mat-error>
              }
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label>Reason</mat-label>
              <textarea matInput rows="4" maxlength="1000" formControlName="reason"></textarea>
              <mat-hint align="end">{{ form.controls.reason.value.length }} / 1000</mat-hint>
            </mat-form-field>
            @if (store.lastError()) {
              <p class="form-error">{{ store.lastError() }}</p>
            }
            <button mat-flat-button color="primary" type="submit" [disabled]="form.invalid || store.submitting()">Submit</button>
          </form>
        </mat-card-content>
      </mat-card>

      <mat-card>
        <mat-card-title>My requests</mat-card-title>
        <mat-card-content>
          <div class="request-list">
            @for (request of requests(); track request.id) {
              @let status = request.status | leaveStatus;
              <article class="request-row">
                <div>
                  <strong>{{ request.leaveType }}</strong>
                  <span>{{ request.startDate }} to {{ request.endDate }} · {{ request.startDate | daysCount: request.endDate }} working days</span>
                </div>
                <span class="status-badge" [class]="status.cssClass">{{ status.label }}</span>
              </article>
            } @empty {
              <p class="muted">No requests yet.</p>
            }
          </div>
          @if (store.nextCursor()) {
            <button mat-button (click)="store.loadMore()">Load more</button>
          }
        </mat-card-content>
      </mat-card>
    </section>
  `
})
export class EmployeeLeaveComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly snackBar = inject(MatSnackBar);
  readonly store = inject(LeaveRequestStore);
  readonly requests = computed(() => this.store.currentRequests());

  readonly form = this.fb.nonNullable.group({
    leaveType: ['Annual' as LeaveType, Validators.required],
    startDate: [new Date(), Validators.required],
    endDate: [new Date(), Validators.required],
    reason: ['', Validators.required]
  }, { validators: [dateRangeValidator] });

  async ngOnInit(): Promise<void> {
    await this.store.load();
  }

  async submit(): Promise<void> {
    if (this.form.invalid || this.store.submitting()) {
      return;
    }

    const value = this.form.getRawValue();
    const ok = await this.store.submit({
      leaveType: value.leaveType,
      startDate: toDateOnly(value.startDate),
      endDate: toDateOnly(value.endDate),
      reason: value.reason
    });

    if (ok) {
      this.snackBar.open('Leave request submitted', 'Close', { duration: 2500 });
      this.form.patchValue({ reason: '' });
    }
  }
}

function dateRangeValidator(control: AbstractControl): ValidationErrors | null {
  const start = control.get('startDate')?.value;
  const end = control.get('endDate')?.value;
  // Only the days: the default is now, but a picked day starts at midnight
  return start && end && toDateOnly(end) < toDateOnly(start) ? { dateRange: true } : null;
}
