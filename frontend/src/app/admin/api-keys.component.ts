import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, FormGroupDirective, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore, Text } from '../core/i18n.store';
import { ApiKey, ApiResponse, CreatedApiKey } from '../core/models';
import { ConfirmDialogComponent, ConfirmDialogData } from '../shared/confirm-dialog.component';
import { LocalDatePipe } from '../shared/local-date.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

const URL = `${API_BASE_URL}/api/admin/api-keys`;

/** Keys with which other systems, such as payroll, read approved leave. A card of the admin area. */
@Component({
  selector: 'app-api-keys',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatTableModule,
    LocalDatePipe,
    TranslatePipe
  ],
  template: `
    <mat-card>
      <mat-card-header><h2 mat-card-title>{{ 'Keys for other systems' | t }}</h2></mat-card-header>
      <mat-card-content>
        <form #directive="ngForm" [formGroup]="form" (ngSubmit)="add(directive)">
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Name of the system' | t }}</mat-label>
            <input matInput maxlength="100" formControlName="name" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Last day of the key (optional)' | t }}</mat-label>
            <input matInput type="date" formControlName="expiresOn" />
          </mat-form-field>
          <button mat-flat-button type="submit">{{ 'Add key' | t }}</button>
        </form>
        <p class="muted">{{ 'With a key, a system such as payroll can read approved and cancelled leave, without the reasons. It cannot change anything.' | t }}</p>
        @if (created(); as value) {
          <div class="secret" role="status">
            <p>{{ 'Enter this key in the other system. Nobody can see it again.' | t }}</p>
            <code>{{ value }}</code>
            <button mat-button type="button" (click)="created.set(null)">{{ 'I saved it' | t }}</button>
          </div>
        }
        @if (keys().length > 0) {
          <table mat-table [dataSource]="keys()" class="data-table">
            <ng-container matColumnDef="name">
              <th mat-header-cell *matHeaderCellDef>{{ 'Name' | t }}</th>
              <td mat-cell [attr.data-label]="'Name' | t" *matCellDef="let key">{{ key.name }}<br /><code class="muted">{{ key.start }}…</code></td>
            </ng-container>
            <ng-container matColumnDef="lastUsedAt">
              <th mat-header-cell *matHeaderCellDef>{{ 'Last used' | t }}</th>
              <td mat-cell [attr.data-label]="'Last used' | t" *matCellDef="let key">
                @if (key.lastUsedAt) {
                  {{ key.lastUsedAt | localDate: 'time' }}
                } @else {
                  {{ 'Never' | t }}
                }
              </td>
            </ng-container>
            <ng-container matColumnDef="expiresAt">
              <th mat-header-cell *matHeaderCellDef>{{ 'Works until' | t }}</th>
              <td mat-cell [attr.data-label]="'Works until' | t" *matCellDef="let key">
                @if (!key.expiresAt) {
                  {{ 'Always' | t }}
                } @else {
                  {{ key.expiresAt | localDate: 'time' }}
                  @if (isOver(key)) {
                    <span class="error">({{ 'Expired' | t }})</span>
                  }
                }
              </td>
            </ng-container>
            <ng-container matColumnDef="actions">
              <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">{{ 'Actions' | t }}</span></th>
              <td mat-cell *matCellDef="let key">
                <button mat-button class="danger" [attr.aria-label]="'Delete {name}' | t: { name: key.name }" (click)="remove(key)">{{ 'Delete' | t }}</button>
              </td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="columns"></tr>
            <tr mat-row *matRowDef="let row; columns: columns"></tr>
          </table>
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
    .secret code {
      overflow-wrap: anywhere;
    }
    .error {
      color: var(--mat-sys-error);
    }
  `
})
export class ApiKeysComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  private readonly i18n = inject(I18nStore);

  readonly columns = ['name', 'lastUsedAt', 'expiresAt', 'actions'];
  readonly keys = signal<ApiKey[]>([]);
  /** The key that was just added. */
  readonly created = signal<string | null>(null);
  readonly form = inject(FormBuilder).nonNullable.group({
    name: ['', [Validators.required, Validators.pattern(/\S/)]],
    expiresOn: ['']
  });

  ngOnInit(): void {
    this.load().catch(() => undefined);
  }

  isOver(key: ApiKey): boolean {
    return !!key.expiresAt && new Date(key.expiresAt) <= new Date();
  }

  async add(directive: FormGroupDirective): Promise<void> {
    if (this.form.invalid) {
      return;
    }

    const { name, expiresOn } = this.form.getRawValue();
    await this.change(async () => {
      const { data } = await firstValueFrom(
        this.http.post<ApiResponse<CreatedApiKey>>(URL, { name: name.trim(), expiresOn: expiresOn || null }));
      this.created.set(data?.key ?? null);
      directive.resetForm();
    }, 'Key added');
  }

  async remove({ id, name }: ApiKey): Promise<void> {
    const data: ConfirmDialogData = {
      title: this.i18n.t('Delete {name}?', { name }),
      text: this.i18n.t('The system cannot read leave any more, until it gets a new key.'),
      confirm: this.i18n.t('Delete'),
      dismiss: this.i18n.t('Cancel')
    };
    if (await firstValueFrom(this.dialog.open(ConfirmDialogComponent, { data }).afterClosed())) {
      await this.change(() => firstValueFrom(this.http.delete(`${URL}/${id}`)), 'Key deleted');
    }
  }

  private async load(): Promise<void> {
    this.keys.set((await firstValueFrom(this.http.get<ApiResponse<ApiKey[]>>(URL))).data ?? []);
  }

  private async change(work: () => Promise<unknown>, done: Text): Promise<void> {
    try {
      await work();
      this.snackBar.open(this.i18n.t(done), this.i18n.t('Close'), { duration: 2500 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Something went wrong'), this.i18n.t('Close'), { duration: 5000 });
    }
  }
}
