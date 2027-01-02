import { HttpClient } from '@angular/common/http';
import { Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatSnackBar } from '@angular/material/snack-bar';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { saveBlob } from '../shared/save-blob';
import { TranslatePipe } from '../shared/translate.pipe';
import { ActivityArchivesComponent } from './activity-archives.component';
import { ActivityLogComponent } from './activity-log.component';
import { LoginHistoryComponent } from './login-history.component';

/** The tab with what happened, in the app and as files. */
@Component({
  selector: 'app-admin-reports',
  imports: [ActivityArchivesComponent, ActivityLogComponent, LoginHistoryComponent, MatButtonModule, MatCardModule, TranslatePipe],
  template: `
    <div class="content-layout single">
      <mat-card>
        <mat-card-header><h2 mat-card-title>{{ 'Files for a spreadsheet' | t }}</h2></mat-card-header>
        <mat-card-content>
          <button mat-stroked-button (click)="downloadCsv('leave-requests.csv')">{{ 'Export Leave CSV' | t }}</button>
          <button mat-stroked-button (click)="downloadCsv('activity-logs.csv')">{{ 'Export Activity CSV' | t }}</button>
        </mat-card-content>
      </mat-card>
      <app-activity-log />
      <app-activity-archives />
      <app-login-history />
    </div>
  `
})
export class AdminReportsComponent {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);
  private readonly snackBar = inject(MatSnackBar);

  async downloadCsv(file: 'leave-requests.csv' | 'activity-logs.csv'): Promise<void> {
    try {
      const blob = await firstValueFrom(
        this.http.get(`${API_BASE_URL}/api/admin/reports/${file}`, {
          params: { lang: this.i18n.lang() },
          responseType: 'blob'
        })
      );
      saveBlob(blob, file);
    } catch {
      this.snackBar.open(this.i18n.t('Failed to export {file}', { file }), this.i18n.t('Close'), { duration: 3000 });
    }
  }
}
