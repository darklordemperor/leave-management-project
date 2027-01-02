import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatSnackBar } from '@angular/material/snack-bar';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { ActivityArchive, ApiResponse } from '../core/models';
import { LocalDatePipe } from '../shared/local-date.pipe';
import { saveBlob } from '../shared/save-blob';
import { TranslatePipe } from '../shared/translate.pipe';

const URL = `${API_BASE_URL}/api/activity-archives`;

/** Old months of the activity log, as a card of the admin area. There is none until HR lets it archive. */
@Component({
  selector: 'app-activity-archives',
  imports: [MatButtonModule, MatCardModule, LocalDatePipe, TranslatePipe],
  template: `
    @if (archives().length > 0) {
      <mat-card>
        <mat-card-header><h2 mat-card-title>{{ 'Archived activity' | t }}</h2></mat-card-header>
        <mat-card-content>
          <p class="muted">{{ 'These months are not in the activity log any more.' | t }}</p>
          <ul>
            @for (archive of archives(); track archive.id) {
              @let month = archive.month | localDate: 'month';
              <li>
                {{ month }} · {{ '{count} entries' | t: { count: archive.entries } }}
                <button mat-button [attr.aria-label]="'Download {name}' | t: { name: month }" (click)="download(archive)">{{ 'Download' | t }}</button>
              </li>
            }
          </ul>
        </mat-card-content>
      </mat-card>
    }
  `
})
export class ActivityArchivesComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);
  private readonly snackBar = inject(MatSnackBar);

  readonly archives = signal<ActivityArchive[]>([]);

  ngOnInit(): void {
    firstValueFrom(this.http.get<ApiResponse<ActivityArchive[]>>(URL))
      .then((response) => this.archives.set(response.data ?? []))
      .catch(() => undefined);
  }

  async download({ id, month }: ActivityArchive): Promise<void> {
    const file = `activity-log-${month.slice(0, 7)}.csv`;
    try {
      saveBlob(await firstValueFrom(this.http.get(`${URL}/${id}`, { responseType: 'blob' })), file);
    } catch {
      this.snackBar.open(this.i18n.t('Failed to export {file}', { file }), this.i18n.t('Close'), { duration: 3000 });
    }
  }
}
