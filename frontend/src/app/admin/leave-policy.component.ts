import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSnackBar } from '@angular/material/snack-bar';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { ApiResponse, LeavePolicy } from '../core/models';
import { ConfirmDialogComponent, ConfirmDialogData } from '../shared/confirm-dialog.component';
import { TranslatePipe } from '../shared/translate.pipe';

/** The rules for leave, as a card of the admin area. */
@Component({
  selector: 'app-leave-policy',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    TranslatePipe
  ],
  template: `
    <mat-card>
      <mat-card-header>
        <h2 mat-card-title>{{ 'Leave policy' | t }}</h2>
      </mat-card-header>
      <mat-card-content>
        <form class="inline-form policy" [formGroup]="policyForm" (ngSubmit)="savePolicy()">
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Default annual days' | t }}</mat-label>
            <input matInput type="number" min="0" step="0.5" formControlName="defaultAnnualDays" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Default sick days' | t }}</mat-label>
            <input matInput type="number" min="0" step="0.5" formControlName="defaultSickDays" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Annual min notice (days)' | t }}</mat-label>
            <input matInput type="number" min="0" max="365" formControlName="annualMinNoticeDays" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Sick leave needs a file from (days)' | t }}</mat-label>
            <input matInput type="number" min="0" step="0.5" formControlName="sickAttachmentThresholdDays" />
            <mat-hint>{{ '0 for never' | t }}</mat-hint>
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Carried-over days expire after' | t }}</mat-label>
            <input matInput formControlName="carryOverExpiry" maxlength="5" placeholder="03-31" />
            <mat-hint>{{ 'Month and day. Empty for never' | t }}</mat-hint>
            <mat-error>{{ 'Write month and day like 03-31' | t }}</mat-error>
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Delete leave files after (months)' | t }}</mat-label>
            <input matInput type="number" min="0" max="240" formControlName="attachmentRetentionMonths" />
            <mat-hint>{{ '0 keeps them' | t }}</mat-hint>
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Delete notifications after (months)' | t }}</mat-label>
            <input matInput type="number" min="0" max="240" formControlName="notificationRetentionMonths" />
            <mat-hint>{{ '0 keeps them' | t }}</mat-hint>
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Move the activity log to files after (months)' | t }}</mat-label>
            <input matInput type="number" min="0" max="240" formControlName="activityLogRetentionMonths" />
            <mat-hint>{{ '0 keeps it in the list' | t }}</mat-hint>
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'HR also approves leave from (days)' | t }}</mat-label>
            <input matInput type="number" min="0" max="365" step="0.5" formControlName="secondApprovalDays" />
            <mat-hint>{{ '0 for never' | t }}</mat-hint>
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Time off for overtime expires after (days)' | t }}</mat-label>
            <input matInput type="number" min="1" max="365" formControlName="compensatoryDaysValidFor" />
          </mat-form-field>
          <fieldset formArrayName="serviceSteps">
            <legend>{{ 'More annual days by years of service' | t }}</legend>
            <p class="muted">{{ 'From the next yearly rollover on. Only the highest step that somebody has reached counts.' | t }}</p>
            @for (step of serviceSteps.controls; track step; let index = $index) {
              <div class="step" [formGroupName]="index">
                <mat-form-field appearance="outline" subscriptSizing="dynamic">
                  <mat-label>{{ 'After years' | t }}</mat-label>
                  <input matInput type="number" min="1" max="60" formControlName="years" />
                </mat-form-field>
                <mat-form-field appearance="outline" subscriptSizing="dynamic">
                  <mat-label>{{ 'Extra days' | t }}</mat-label>
                  <input matInput type="number" min="0.5" max="365" step="0.5" formControlName="extraDays" />
                </mat-form-field>
                <button mat-button type="button" class="danger" [attr.aria-label]="'Remove step {number}' | t: { number: index + 1 }" (click)="removeStep(index)">{{ 'Remove' | t }}</button>
              </div>
            }
            @if (serviceSteps.length < 10) {
              <button mat-stroked-button type="button" (click)="addStep()">{{ 'Add a step' | t }}</button>
            }
          </fieldset>
          <mat-checkbox formControlName="scaleByWorkingDays">{{ 'Who works on fewer than five days a week gets fewer days from the next year on' | t }}</mat-checkbox>
          <mat-checkbox formControlName="prorateFirstYear">{{ 'Who joins during the year gets annual days only for the months that are left' | t }}</mat-checkbox>
          @if (failed()) {
            <p class="form-error" role="alert">{{ 'This could not be loaded.' | t }}</p>
          }
          <button mat-flat-button type="submit" [disabled]="policyForm.disabled">{{ 'Save policy' | t }}</button>
        </form>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .inline-form {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
      margin-bottom: 16px;
    }

    fieldset {
      display: grid;
      flex: 1 1 100%;
      gap: 12px;
      justify-items: start;
      margin: 0;
      padding: 12px 16px;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 8px;
    }

    fieldset p {
      margin: 0;
    }

    .step {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
    }

    /* Its labels are long */
    .policy mat-form-field {
      flex: 1 1 290px;
      max-width: 380px;
    }

    .policy .step mat-form-field {
      flex: 0 1 150px;
    }
  `
})
export class LeavePolicyComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly i18n = inject(I18nStore);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);

  readonly policyForm = this.fb.nonNullable.group({
    defaultAnnualDays: [10, [Validators.required, Validators.min(0)]],
    defaultSickDays: [5, [Validators.required, Validators.min(0)]],
    annualMinNoticeDays: [0, [Validators.required, Validators.min(0), Validators.max(365)]],
    sickAttachmentThresholdDays: [0, [Validators.required, Validators.min(0)]],
    prorateFirstYear: [true],
    carryOverExpiry: ['', Validators.pattern(/^(0[1-9]|1[0-2])-(0[1-9]|[12]\d|3[01])$/)],
    attachmentRetentionMonths: [0, [Validators.required, Validators.min(0), Validators.max(240)]],
    notificationRetentionMonths: [0, [Validators.required, Validators.min(0), Validators.max(240)]],
    activityLogRetentionMonths: [0, [Validators.required, Validators.min(0), Validators.max(240)]],
    secondApprovalDays: [0, [Validators.required, Validators.min(0), Validators.max(365)]],
    compensatoryDaysValidFor: [90, [Validators.required, Validators.min(1), Validators.max(365)]],
    scaleByWorkingDays: [false],
    serviceSteps: this.fb.array<ReturnType<typeof this.newStep>>([])
  });
  readonly failed = signal(false);
  readonly serviceSteps = this.policyForm.controls.serviceSteps;
  /** What is saved, to ask before a change that deletes files. */
  private savedRetention = 0;

  ngOnInit(): void {
    // Until the saved policy is here, nobody can type into the form, or save what it starts with
    this.policyForm.disable();
    this.load().catch(() => this.failed.set(true));
  }

  private async load(): Promise<void> {
    const { data } = await firstValueFrom(this.http.get<ApiResponse<LeavePolicy>>(`${API_BASE_URL}/api/leave-policy`));
    if (!data) {
      return;
    }

    this.policyForm.patchValue({
      defaultAnnualDays: data.defaultAnnualDays,
      defaultSickDays: data.defaultSickDays,
      annualMinNoticeDays: data.annualMinNoticeDays,
      sickAttachmentThresholdDays: data.sickAttachmentThresholdDays,
      prorateFirstYear: data.prorateFirstYear ?? true,
      carryOverExpiry: data.carryOverExpiry ?? '',
      attachmentRetentionMonths: data.attachmentRetentionMonths ?? 0,
      notificationRetentionMonths: data.notificationRetentionMonths ?? 0,
      activityLogRetentionMonths: data.activityLogRetentionMonths ?? 0,
      secondApprovalDays: data.secondApprovalDays ?? 0,
      compensatoryDaysValidFor: data.compensatoryDaysValidFor ?? 90,
      scaleByWorkingDays: data.scaleByWorkingDays ?? false
    });
    this.serviceSteps.clear();
    for (const { years, extraDays } of data.serviceSteps ?? []) {
      this.serviceSteps.push(this.newStep(years, extraDays));
    }
    this.savedRetention = data.attachmentRetentionMonths ?? 0;
    this.policyForm.enable();
  }

  private newStep(years: number | null = null, extraDays: number | null = null) {
    return this.fb.group({
      years: [years, [Validators.required, Validators.min(1), Validators.max(60)]],
      extraDays: [extraDays, [Validators.required, Validators.min(0.5), Validators.max(365)]]
    });
  }

  addStep(): void {
    this.serviceSteps.push(this.newStep());
  }

  removeStep(index: number): void {
    this.serviceSteps.removeAt(index);
  }

  async savePolicy(): Promise<void> {
    if (this.policyForm.invalid) {
      this.policyForm.markAllAsTouched();
      return;
    }

    const months = this.policyForm.controls.attachmentRetentionMonths.value;
    if (months > 0 && (this.savedRetention === 0 || months < this.savedRetention)) {
      const data: ConfirmDialogData = {
        title: this.i18n.t('Delete old leave files?'),
        text: this.i18n.t(
          'Files of leave that ended more than {months} months ago are deleted within the next hours, and nobody can get them back.', { months }),
        confirm: this.i18n.t('Save policy'),
        dismiss: this.i18n.t('Cancel')
      };
      if (!(await firstValueFrom(this.dialog.open(ConfirmDialogComponent, { data }).afterClosed()))) {
        return;
      }
    }

    try {
      await firstValueFrom(this.http.put(`${API_BASE_URL}/api/leave-policy`, this.policyForm.getRawValue()));
      this.savedRetention = months;
      this.snackBar.open(this.i18n.t('Leave policy saved'), this.i18n.t('Close'), { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to save policy'), this.i18n.t('Close'), { duration: 3000 });
    }
  }
}
