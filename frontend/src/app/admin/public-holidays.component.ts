import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { ApiResponse, PublicHoliday } from '../core/models';
import { ReadableDatesPipe } from '../shared/readable-dates.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

/** Days on which nobody needs leave, as a card of the admin area. */
@Component({
  selector: 'app-public-holidays',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatTableModule,
    ReadableDatesPipe,
    TranslatePipe
  ],
  template: `
    <mat-card>
      <mat-card-header>
        <h2 mat-card-title>{{ 'Public holidays' | t }}</h2>
      </mat-card-header>
      <mat-card-content>
        <form class="inline-form" [formGroup]="holidayForm" (ngSubmit)="addHoliday()">
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Date' | t }}</mat-label>
            <input matInput type="date" formControlName="date" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Holiday name' | t }}</mat-label>
            <input matInput formControlName="name" maxlength="150" />
          </mat-form-field>
          <button mat-flat-button type="submit">{{ 'Add holiday' | t }}</button>
          <input #holidayFile type="file" hidden accept=".csv,.ics" (change)="importHolidays($event)" />
          <button mat-stroked-button type="button" (click)="holidayFile.click()">{{ 'Import a file' | t }}</button>
        </form>

        <p class="muted">{{ 'A .csv file with lines such as 2027-04-13,Songkran or a calendar file (.ics) adds a whole year.' | t }}</p>
        @if (holidays().length > 0) {
          <table mat-table [dataSource]="holidays()" class="data-table">
            <ng-container matColumnDef="date">
              <th mat-header-cell *matHeaderCellDef>{{ 'Date' | t }}</th>
              <td mat-cell [attr.data-label]="'Date' | t" *matCellDef="let h">{{ h.date | readableDates }}</td>
            </ng-container>
            <ng-container matColumnDef="name">
              <th mat-header-cell *matHeaderCellDef>{{ 'Name' | t }}</th>
              <td mat-cell [attr.data-label]="'Name' | t" *matCellDef="let h">{{ h.name }}</td>
            </ng-container>
            <ng-container matColumnDef="actions">
              <th mat-header-cell *matHeaderCellDef></th>
              <td mat-cell *matCellDef="let h">
                <button mat-button class="danger" (click)="deleteHoliday(h)">{{ 'Remove' | t }}</button>
              </td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="holidayColumns"></tr>
            <tr mat-row *matRowDef="let row; columns: holidayColumns"></tr>
          </table>
        }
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
  `
})
export class PublicHolidaysComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly i18n = inject(I18nStore);
  private readonly snackBar = inject(MatSnackBar);

  readonly holidays = signal<PublicHoliday[]>([]);
  readonly holidayColumns = ['date', 'name', 'actions'];
  readonly holidayForm = this.fb.nonNullable.group({
    date: ['', Validators.required],
    name: ['', Validators.required]
  });

  ngOnInit(): void {
    this.load().catch(() => undefined);
  }

  private async load(): Promise<void> {
    const { data } = await firstValueFrom(this.http.get<ApiResponse<PublicHoliday[]>>(`${API_BASE_URL}/api/public-holidays`));
    this.holidays.set(data ?? []);
  }

  async addHoliday(): Promise<void> {
    if (this.holidayForm.invalid) {
      return;
    }

    const { date, name } = this.holidayForm.getRawValue();
    try {
      const res = await firstValueFrom(
        this.http.post<ApiResponse<PublicHoliday>>(`${API_BASE_URL}/api/public-holidays`, { date, name: name.trim() })
      );
      if (res.data) {
        this.holidays.update((list) => [...list, res.data!].sort((a, b) => a.date.localeCompare(b.date)));
        this.holidayForm.reset({ date: '', name: '' });
        this.snackBar.open(this.i18n.t('Public holiday added') + this.adjusted(res.data.leaveAdjusted), this.i18n.t('Close'), { duration: 4000 });
      }
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to add public holiday'), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  async importHolidays(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    // So the same file can be chosen again after it was corrected
    input.value = '';
    if (!file) {
      return;
    }

    const body = new FormData();
    body.append('file', file);
    try {
      const res = await firstValueFrom(
        this.http.post<ApiResponse<{ added: number; skipped: number; leaveAdjusted?: number }>>(`${API_BASE_URL}/api/public-holidays/import`, body)
      );
      this.snackBar.open(
        this.i18n.t('{added} holidays added, {skipped} were there already', { added: res.data?.added, skipped: res.data?.skipped })
          + this.adjusted(res.data?.leaveAdjusted),
        this.i18n.t('Close'), { duration: 6000 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to import holidays'), this.i18n.t('Close'), { duration: 6000 });
    }
  }

  /** People with leave on a new holiday get the day back. */
  private adjusted(count = 0): string {
    return count > 0 ? `. ${this.i18n.t('Leave requests that got days back: {count}', { count })}` : '';
  }

  async deleteHoliday(holiday: PublicHoliday): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${API_BASE_URL}/api/public-holidays/${holiday.id}`));
      this.holidays.update((list) => list.filter((h) => h.id !== holiday.id));
      this.snackBar.open(this.i18n.t('Public holiday removed'), this.i18n.t('Close'), { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to remove public holiday'), this.i18n.t('Close'), { duration: 3000 });
    }
  }
}
