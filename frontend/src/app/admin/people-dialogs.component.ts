import { Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { I18nStore } from '../core/i18n.store';
import { ImportInvitationsResult, RolloverPreview } from '../core/models';
import { toDateOnly, WEEKDAYS } from '../shared/date-only';
import { LeaveTypeNamePipe } from '../shared/leave-type-name.pipe';
import { TranslatePipe } from '../shared/translate.pipe';
import { ReassignManagerDialogData } from './admin-dialogs.component';

export interface ChangeRoleResult {
  role: 'Manager' | 'Employee';
  managerUsername: string | null;
  replacementManagerUsername: string | null;
}

/** Makes an employee a manager, or the other way round. */
@Component({
  selector: 'app-change-role-dialog',
  imports: [ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatSelectModule, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ (role === 'Manager' ? 'Make {name} a manager?' : 'Make {name} an employee?') | t: { name: data.user.username } }}</h2>
    <mat-dialog-content>
      <p>{{ 'They have to sign in again. Their leave and their leave days stay.' | t }}</p>
      @if (role === 'Manager') {
        <p>{{ 'HR decides about the leave of managers.' | t }}</p>
      } @else {
        <form class="dialog-form" [formGroup]="form" id="change-role-form" (ngSubmit)="save()">
          <mat-form-field appearance="outline">
            <mat-label>{{ 'Who takes over the team' | t }}</mat-label>
            <mat-select formControlName="replacement">
              <mat-option value="">{{ 'Nobody: there is no team' | t }}</mat-option>
              @for (mgr of data.managers; track mgr.id) {
                <mat-option [value]="mgr.username">{{ mgr.username }} ({{ mgr.firstName }} {{ mgr.lastName }})</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>{{ 'Their manager from now on' | t }}</mat-label>
            <mat-select formControlName="manager">
              <mat-option value="">{{ 'No manager' | t }}</mat-option>
              @for (mgr of data.managers; track mgr.id) {
                <mat-option [value]="mgr.username">{{ mgr.username }} ({{ mgr.firstName }} {{ mgr.lastName }})</mat-option>
              }
            </mat-select>
          </mat-form-field>
        </form>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Cancel' | t }}</button>
      <button mat-flat-button (click)="save()">{{ 'Change role' | t }}</button>
    </mat-dialog-actions>
  `
})
export class ChangeRoleDialogComponent {
  private readonly dialogRef = inject(MatDialogRef<ChangeRoleDialogComponent, ChangeRoleResult>);
  readonly data = inject<ReassignManagerDialogData>(MAT_DIALOG_DATA);
  readonly role = this.data.user.role === 'Employee' ? 'Manager' : 'Employee';
  readonly form = inject(FormBuilder).nonNullable.group({ replacement: [''], manager: [''] });

  save(): void {
    const { replacement, manager } = this.form.getRawValue();
    this.dialogRef.close({ role: this.role, managerUsername: manager || null, replacementManagerUsername: replacement || null });
  }
}

/** Closes with the names of the days. */
@Component({
  selector: 'app-working-days-dialog',
  imports: [ReactiveFormsModule, MatButtonModule, MatCheckboxModule, MatDialogModule, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'Working days of {name}' | t: { name: data.user.username } }}</h2>
    <mat-dialog-content>
      <p>{{ 'Leave costs only these days. Requests that are there already keep what they cost. The leave policy says whether the next year gives fewer days.' | t }}</p>
      <form class="days" [formGroup]="form" id="working-days-form" (ngSubmit)="save()">
        @for (day of days; track day) {
          <mat-checkbox [formControlName]="day">{{ day | t }}</mat-checkbox>
        }
      </form>
      @if (chosen().length === 0) {
        <p class="form-error" role="alert">{{ 'Choose at least one day' | t }}</p>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Cancel' | t }}</button>
      <button mat-flat-button type="submit" form="working-days-form">{{ 'Save' | t }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    .days {
      display: grid;
    }
  `
})
export class WorkingDaysDialogComponent {
  private readonly dialogRef = inject(MatDialogRef<WorkingDaysDialogComponent, string[]>);
  readonly data = inject<Pick<ReassignManagerDialogData, 'user'>>(MAT_DIALOG_DATA);
  /** The week starts on Monday, like in the calendar. */
  readonly days = [...WEEKDAYS.slice(1), WEEKDAYS[0]];
  readonly form = inject(FormBuilder).nonNullable.record(Object.fromEntries(this.days.map((day, index) =>
    [day, this.data.user.workingDays ? this.data.user.workingDays.includes(day) : index < 5])));

  chosen(): string[] {
    return this.days.filter((day) => this.form.getRawValue()[day]);
  }

  save(): void {
    if (this.chosen().length > 0) {
      this.dialogRef.close(this.chosen());
    }
  }
}

export interface LastWorkingDayDialogResult {
  /** Null when they stay. */
  lastWorkingDay: string | null;
  replacementManagerUsername: string | null;
}

@Component({
  selector: 'app-last-working-day-dialog',
  imports: [ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'Last working day of {name}' | t: { name: data.user.username } }}</h2>
    <mat-dialog-content>
      <p>{{ 'Leave after it is cancelled, and annual days are only given for the months until then. The account closes when the day is over.' | t }}</p>
      <form class="dialog-form" [formGroup]="form" id="last-working-day-form" (ngSubmit)="save()">
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Last working day' | t }}</mat-label>
          <input matInput type="date" [min]="today" formControlName="day" />
        </mat-form-field>
        @if (data.user.role === 'Manager') {
          <mat-form-field appearance="outline">
            <mat-label>{{ 'Who takes over the team' | t }}</mat-label>
            <mat-select formControlName="replacement">
              <mat-option value="">{{ 'HR' | t }}</mat-option>
              @for (mgr of data.managers; track mgr.id) {
                <mat-option [value]="mgr.username">{{ mgr.username }} ({{ mgr.firstName }} {{ mgr.lastName }})</mat-option>
              }
            </mat-select>
          </mat-form-field>
        }
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Cancel' | t }}</button>
      @if (data.user.lastWorkingDay) {
        <button mat-button (click)="remove()">{{ 'They stay' | t }}</button>
      }
      <button mat-flat-button class="danger" type="submit" form="last-working-day-form">{{ 'Save' | t }}</button>
    </mat-dialog-actions>
  `
})
export class LastWorkingDayDialogComponent {
  private readonly dialogRef = inject(MatDialogRef<LastWorkingDayDialogComponent, LastWorkingDayDialogResult>);
  readonly data = inject<ReassignManagerDialogData>(MAT_DIALOG_DATA);
  readonly today = toDateOnly(new Date());
  readonly form = inject(FormBuilder).nonNullable.group({ day: [this.data.user.lastWorkingDay ?? ''], replacement: [''] });

  save(): void {
    const { day, replacement } = this.form.getRawValue();
    if (day) {
      this.dialogRef.close({ lastWorkingDay: day, replacementManagerUsername: replacement || null });
    }
  }

  remove(): void {
    this.dialogRef.close({ lastWorkingDay: null, replacementManagerUsername: null });
  }
}

/** What a file would invite. Closes with true to create the invitations. */
@Component({
  selector: 'app-import-invitations-dialog',
  imports: [MatButtonModule, MatDialogModule, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'People in this file: {count}' | t: { count: result.rows.length } }}</h2>
    <mat-dialog-content tabindex="0">
      @if (errors > 0) {
        <p class="form-error" role="alert">{{ 'Lines with a problem: {count}. Correct the file and choose it again. Nobody was invited.' | t: { count: errors } }}</p>
      }
      <table class="preview" tabindex="0">
        <thead>
          <tr>
            <th scope="col">{{ 'Line' | t }}</th>
            <th scope="col">{{ 'Name' | t }}</th>
            <th scope="col">{{ 'Role' | t }}</th>
            <th scope="col">{{ 'Manager' | t }}</th>
            <th scope="col">{{ 'Problem' | t }}</th>
          </tr>
        </thead>
        <tbody>
          @for (row of result.rows; track row.line) {
            <tr [class.problem]="row.error">
              <td>{{ row.line }}</td>
              <td>{{ row.name }}</td>
              <td>{{ row.role === 'Manager' || row.role === 'Employee' ? (row.role | t) : row.role }}</td>
              <td>{{ row.managerUsername || '-' }}</td>
              <td>{{ row.error ? problem(row.error) : '-' }}</td>
            </tr>
          }
        </tbody>
      </table>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Close' | t }}</button>
      @if (errors === 0) {
        <button mat-flat-button [mat-dialog-close]="true">{{ 'Create invitations' | t }}</button>
      }
    </mat-dialog-actions>
  `
})
export class ImportInvitationsDialogComponent {
  private readonly i18n = inject(I18nStore);
  readonly result = inject<ImportInvitationsResult>(MAT_DIALOG_DATA);
  readonly errors = this.result.rows.filter((row) => row.error).length;

  problem(text: string): string {
    return this.i18n.fromApi(text);
  }
}

/** What the rollover would do. Closes with true to run it. */
@Component({
  selector: 'app-rollover-preview-dialog',
  imports: [MatButtonModule, MatDialogModule, LeaveTypeNamePipe, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'Rollover to {year}' | t: { year: preview.year } }}</h2>
    <mat-dialog-content tabindex="0">
      @if (preview.alreadyCompleted) {
        <p class="form-error" role="alert">{{ 'This year was started already, so nothing would change.' | t }}</p>
      } @else if (conflicts > 0) {
        <p class="form-error" role="alert">{{ 'People who booked more than they would get: {count}. Change their leave or the days first.' | t: { count: conflicts } }}</p>
      } @else {
        <p>{{ 'Nothing has changed yet.' | t }}</p>
      }
      <table class="preview" tabindex="0">
        <thead>
          <tr>
            <th scope="col">{{ 'Name' | t }}</th>
            <th scope="col">{{ 'Annual days of the year' | t }}</th>
            <th scope="col">{{ 'Annual days now' | t }}</th>
            <th scope="col">{{ 'Carried over' | t }}</th>
            <th scope="col">{{ 'Lost' | t }}</th>
            <th scope="col">{{ 'Booked already' | t }}</th>
            <th scope="col">{{ 'New annual days' | t }}</th>
            <th scope="col">{{ 'New sick days' | t }}</th>
          </tr>
        </thead>
        <tbody>
          @for (person of preview.people; track person.userId) {
            <tr [class.problem]="person.conflicts.length > 0">
              <td>
                {{ person.name }}
                @for (type of person.conflicts; track type) {
                  <br />{{ 'Too much booked: {type}' | t: { type: (type | leaveType) } }}
                }
              </td>
              <td>{{ person.annualEntitlement }}</td>
              <td>{{ person.annualDaysNow }}</td>
              <td>{{ person.carriedOverDays }}</td>
              <td>{{ person.lostDays }}</td>
              <td>{{ person.annualDaysBooked }}</td>
              <td><strong>{{ person.newAnnualDays }}</strong></td>
              <td>{{ person.newSickDays }}</td>
            </tr>
          }
        </tbody>
      </table>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Close' | t }}</button>
      @if (!preview.alreadyCompleted && conflicts === 0) {
        <button mat-flat-button [mat-dialog-close]="true">{{ 'Run rollover' | t }}</button>
      }
    </mat-dialog-actions>
  `
})
export class RolloverPreviewDialogComponent {
  readonly preview = inject<RolloverPreview>(MAT_DIALOG_DATA);
  readonly conflicts = this.preview.people.filter((person) => person.conflicts.length > 0).length;
}
