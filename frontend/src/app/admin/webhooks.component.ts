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
import { ApiResponse, CreatedWebhook, Webhook } from '../core/models';
import { ConfirmDialogComponent, ConfirmDialogData } from '../shared/confirm-dialog.component';
import { LocalDatePipe } from '../shared/local-date.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

const URL = `${API_BASE_URL}/api/webhooks`;

/** Other systems that get a message about approved leave, as a card of the admin area. */
@Component({
  selector: 'app-webhooks',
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
      <mat-card-header><h2 mat-card-title>{{ 'Messages to other systems (webhooks)' | t }}</h2></mat-card-header>
      <mat-card-content>
        <form #directive="ngForm" [formGroup]="form" (ngSubmit)="add(directive)">
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Name of the system' | t }}</mat-label>
            <input matInput maxlength="100" formControlName="name" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Address (https)' | t }}</mat-label>
            <input matInput type="url" maxlength="500" placeholder="https://" formControlName="url" />
          </mat-form-field>
          <button mat-flat-button type="submit">{{ 'Add webhook' | t }}</button>
        </form>
        <p class="muted">{{ 'The system gets the name, the type, and the days of leave that is approved, changed, or cancelled. It never gets the reason.' | t }}</p>
        @if (secret(); as value) {
          <div class="secret" role="status">
            <p>{{ 'Enter this secret in the other system, which checks the signature with it. Nobody can see it again.' | t }}</p>
            <code>{{ value }}</code>
            <button mat-button type="button" (click)="secret.set(null)">{{ 'I saved it' | t }}</button>
          </div>
        }
        @if (webhooks().length > 0) {
          <table mat-table [dataSource]="webhooks()" class="data-table">
            <ng-container matColumnDef="name">
              <th mat-header-cell *matHeaderCellDef>{{ 'Name' | t }}</th>
              <td mat-cell [attr.data-label]="'Name' | t" *matCellDef="let webhook">{{ webhook.name }}<br /><span class="muted url">{{ webhook.url }}</span></td>
            </ng-container>
            <ng-container matColumnDef="state">
              <th mat-header-cell *matHeaderCellDef>{{ 'Messages' | t }}</th>
              <td mat-cell [attr.data-label]="'Messages' | t" *matCellDef="let webhook">
                @if (webhook.lastDeliveredAt) {
                  <div>{{ 'Last delivered' | t }}: {{ webhook.lastDeliveredAt | localDate: 'time' }}</div>
                }
                @if (webhook.waiting) {
                  <div>{{ '{count} waiting' | t: { count: webhook.waiting } }}</div>
                }
                @if (webhook.failed) {
                  <div class="error">{{ '{count} given up' | t: { count: webhook.failed } }}</div>
                }
                @if (webhook.lastError) {
                  <div class="error">{{ i18n.fromApi(webhook.lastError) }}</div>
                }
              </td>
            </ng-container>
            <ng-container matColumnDef="actions">
              <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">{{ 'Actions' | t }}</span></th>
              <td mat-cell *matCellDef="let webhook">
                <button mat-button [attr.aria-label]="'Test {name}' | t: { name: webhook.name }" [disabled]="busy()" (click)="test(webhook)">{{ 'Test' | t }}</button>
                @if (webhook.failed) {
                  <button mat-button [attr.aria-label]="'Send again to {name}' | t: { name: webhook.name }" [disabled]="busy()" (click)="retry(webhook)">{{ 'Send again' | t }}</button>
                }
                <button mat-button class="danger" [attr.aria-label]="'Delete {name}' | t: { name: webhook.name }" [disabled]="busy()" (click)="remove(webhook)">{{ 'Delete' | t }}</button>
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
    .secret code,
    .url {
      overflow-wrap: anywhere;
    }
    .error {
      color: var(--mat-sys-error);
    }
  `
})
export class WebhooksComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  readonly i18n = inject(I18nStore);

  readonly columns = ['name', 'state', 'actions'];
  readonly webhooks = signal<Webhook[]>([]);
  /** Of the webhook that was just added. */
  readonly secret = signal<string | null>(null);
  readonly busy = signal(false);
  readonly form = inject(FormBuilder).nonNullable.group({
    name: ['', [Validators.required, Validators.pattern(/\S/)]],
    url: ['', [Validators.required, Validators.pattern(/^\s*https:\/\/\S+\s*$/i)]]
  });

  ngOnInit(): void {
    this.load().catch(() => undefined);
  }

  async add(directive: FormGroupDirective): Promise<void> {
    if (this.form.invalid) {
      return;
    }

    const { name, url } = this.form.getRawValue();
    await this.change(async () => {
      const created = await firstValueFrom(
        this.http.post<ApiResponse<CreatedWebhook>>(URL, { name: name.trim(), url: url.trim() }));
      this.secret.set(created.data?.secret ?? null);
      directive.resetForm();
    }, 'Webhook added');
  }

  async test({ id }: Webhook): Promise<void> {
    await this.change(() => firstValueFrom(this.http.post(`${URL}/${id}/test`, null)), 'The test message arrived');
  }

  async retry({ id }: Webhook): Promise<void> {
    await this.change(() => firstValueFrom(this.http.post(`${URL}/${id}/retry`, null)), 'The messages are sent again within a minute');
  }

  async remove({ id, name }: Webhook): Promise<void> {
    const data: ConfirmDialogData = {
      title: this.i18n.t('Delete {name}?', { name }),
      text: this.i18n.t('The system gets no more messages, and those that wait are lost. Adding it again gives a new secret.'),
      confirm: this.i18n.t('Delete'),
      dismiss: this.i18n.t('Cancel')
    };
    if (await firstValueFrom(this.dialog.open(ConfirmDialogComponent, { data }).afterClosed())) {
      await this.change(() => firstValueFrom(this.http.delete(`${URL}/${id}`)), 'Webhook deleted');
    }
  }

  private async load(): Promise<void> {
    this.webhooks.set((await firstValueFrom(this.http.get<ApiResponse<Webhook[]>>(URL))).data ?? []);
  }

  private async change(work: () => Promise<unknown>, done: Text): Promise<void> {
    this.busy.set(true);
    try {
      await work();
      this.snackBar.open(this.i18n.t(done), this.i18n.t('Close'), { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Something went wrong'), this.i18n.t('Close'), { duration: 5000 });
    } finally {
      this.busy.set(false);
    }

    await this.load().catch(() => undefined);
  }
}
