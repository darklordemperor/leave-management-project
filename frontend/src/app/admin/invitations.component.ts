import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { ApiResponse, ImportInvitationsResult, Invitation, Page, UserRole } from '../core/models';
import { TranslatePipe } from '../shared/translate.pipe';
import { ImportInvitationsDialogComponent } from './people-dialogs.component';

/** Codes with which new people create their account, as a card of the admin area. */
@Component({
  selector: 'app-invitations',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatTableModule,
    TranslatePipe
  ],
  template: `
    <mat-card>
      <mat-card-header>
        <h2 mat-card-title>{{ 'Registration invitations' | t }}</h2>
      </mat-card-header>
      <mat-card-content>
        <form class="inline-form" [formGroup]="inviteForm" (ngSubmit)="createInvitation()">
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Role' | t }}</mat-label>
            <mat-select formControlName="role">
              <mat-option value="Employee">{{ 'Employee' | t }}</mat-option>
              <mat-option value="Manager">{{ 'Manager' | t }}</mat-option>
              <mat-option value="HRAdmin">{{ 'HRAdmin' | t }}</mat-option>
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'For whom (optional)' | t }}</mat-label>
            <input matInput formControlName="name" maxlength="200" />
          </mat-form-field>
          @if (inviteForm.controls.role.value === 'Employee') {
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Manager username (optional)' | t }}</mat-label>
              <input matInput formControlName="managerUsername" />
            </mat-form-field>
          }
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Expires in (days)' | t }}</mat-label>
            <input matInput type="number" min="1" max="90" formControlName="expiresInDays" />
          </mat-form-field>
          <button mat-flat-button type="submit">{{ 'Create invitation' | t }}</button>
          <input #invitationFile type="file" hidden accept=".csv" (change)="importInvitations($event)" />
          <button mat-stroked-button type="button" (click)="invitationFile.click()">{{ 'Invite many from a file' | t }}</button>
        </form>

        <p class="muted">{{ 'A .csv file with a line for each person: name,role,manager. For example Eli Employee,Employee,mina. You see every line before anything is created.' | t }}</p>

        @if (invitations().length > 0) {
          <table mat-table [dataSource]="invitations()" class="data-table">
            <ng-container matColumnDef="code">
              <th mat-header-cell *matHeaderCellDef>{{ 'Code' | t }}</th>
              <td mat-cell [attr.data-label]="'Code' | t" *matCellDef="let inv"><code>{{ inv.code }}</code></td>
            </ng-container>
            <ng-container matColumnDef="name">
              <th mat-header-cell *matHeaderCellDef>{{ 'For whom' | t }}</th>
              <td mat-cell [attr.data-label]="'For whom' | t" *matCellDef="let inv">{{ inv.name || '-' }}</td>
            </ng-container>
            <ng-container matColumnDef="role">
              <th mat-header-cell *matHeaderCellDef>{{ 'Role' | t }}</th>
              <td mat-cell [attr.data-label]="'Role' | t" *matCellDef="let inv">{{ inv.role | t }}</td>
            </ng-container>
            <ng-container matColumnDef="manager">
              <th mat-header-cell *matHeaderCellDef>{{ 'Manager' | t }}</th>
              <td mat-cell [attr.data-label]="'Manager' | t" *matCellDef="let inv">{{ inv.managerUsername || '-' }}</td>
            </ng-container>
            <ng-container matColumnDef="status">
              <th mat-header-cell *matHeaderCellDef>{{ 'Status' | t }}</th>
              <td mat-cell [attr.data-label]="'Status' | t" *matCellDef="let inv">{{ (inv.usedAt ? 'Used' : 'Active') | t }}</td>
            </ng-container>
            <ng-container matColumnDef="actions">
              <th mat-header-cell *matHeaderCellDef></th>
              <td mat-cell *matCellDef="let inv">
                @if (!inv.usedAt) {
                  <button mat-button class="danger" (click)="revokeInvitation(inv)">{{ 'Revoke' | t }}</button>
                }
              </td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="inviteColumns"></tr>
            <tr mat-row *matRowDef="let row; columns: inviteColumns"></tr>
          </table>
        }
        @if (nextInvitationCursor()) {
          <button mat-button (click)="loadMoreInvitations()">{{ 'Load more' | t }}</button>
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
export class InvitationsComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly i18n = inject(I18nStore);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);

  readonly invitations = signal<Invitation[]>([]);
  readonly nextInvitationCursor = signal<string | null>(null);
  readonly inviteColumns = ['code', 'name', 'role', 'manager', 'status', 'actions'];
  readonly inviteForm = this.fb.nonNullable.group({
    role: ['Employee' as UserRole, Validators.required],
    name: [''],
    managerUsername: [''],
    expiresInDays: [7, [Validators.required, Validators.min(1), Validators.max(90)]]
  });

  ngOnInit(): void {
    this.load().catch(() => undefined);
  }

  private async load(): Promise<void> {
    const { data } = await firstValueFrom(this.http.get<ApiResponse<Page<Invitation>>>(`${API_BASE_URL}/api/admin/invitations`));
    this.invitations.set(data?.items ?? []);
    this.nextInvitationCursor.set(data?.nextCursor ?? null);
  }

  async createInvitation(): Promise<void> {
    if (this.inviteForm.invalid) {
      return;
    }

    const { role, name, managerUsername, expiresInDays } = this.inviteForm.getRawValue();
    try {
      const res = await firstValueFrom(
        this.http.post<ApiResponse<Invitation>>(`${API_BASE_URL}/api/admin/invitations`, {
          role,
          managerUsername: role === 'Employee' && managerUsername.trim() ? managerUsername.trim() : null,
          expiresInDays,
          name: name.trim() || null
        })
      );
      if (res.data) {
        this.invitations.update((list) => [res.data!, ...list]);
        this.snackBar.open(this.i18n.t('Invitation created: {code}', { code: res.data.code }), this.i18n.t('Close'), { duration: 4000 });
      }
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to create invitation'), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  async importInvitations(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) {
      return;
    }

    const send = (checkOnly: boolean) => {
      const body = new FormData();
      body.append('file', file);
      return firstValueFrom(this.http.post<ApiResponse<ImportInvitationsResult>>(
        `${API_BASE_URL}/api/admin/invitations/import`, body,
        { params: { expiresInDays: this.inviteForm.controls.expiresInDays.value, checkOnly } }));
    };
    const ask = (data: ImportInvitationsResult | null) => firstValueFrom(
      this.dialog.open<ImportInvitationsDialogComponent, ImportInvitationsResult | null, boolean>(
        ImportInvitationsDialogComponent, { data, width: '760px', maxWidth: '95vw' }).afterClosed());
    try {
      if (!(await ask((await send(true)).data))) {
        return;
      }

      const { data } = await send(false);
      if (!data?.created.length) {
        // Meanwhile a manager of the file was deactivated
        await ask(data);
        return;
      }

      this.invitations.update((list) => [...data.created, ...list]);
      this.snackBar.open(this.i18n.t('Invitations created: {count}', { count: data.created.length }), this.i18n.t('Close'), { duration: 4000 });
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to create invitation'), this.i18n.t('Close'), { duration: 6000 });
    }
  }

  async loadMoreInvitations(): Promise<void> {
    const cursor = this.nextInvitationCursor();
    if (!cursor) {
      return;
    }

    const response = await firstValueFrom(
      this.http.get<ApiResponse<Page<Invitation>>>(`${API_BASE_URL}/api/admin/invitations`, { params: { cursor } }));
    if (this.nextInvitationCursor() === cursor) {
      this.invitations.update((list) => [...list, ...(response.data?.items ?? [])]);
      this.nextInvitationCursor.set(response.data?.nextCursor ?? null);
    }
  }

  async revokeInvitation(inv: Invitation): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${API_BASE_URL}/api/admin/invitations/${inv.id}`));
      this.invitations.update((list) => list.filter((i) => i.id !== inv.id));
      this.snackBar.open(this.i18n.t('Invitation revoked'), this.i18n.t('Close'), { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to revoke invitation'), this.i18n.t('Close'), { duration: 3000 });
    }
  }
}
