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
import { DepartmentStore } from '../core/department.store';
import { I18nStore, Text } from '../core/i18n.store';
import { Department } from '../core/models';
import { TranslatePipe } from '../shared/translate.pipe';

const URL = `${API_BASE_URL}/api/departments`;

/** The list of departments, as a card of the admin area. */
@Component({
  selector: 'app-departments',
  imports: [ReactiveFormsModule, MatButtonModule, MatCardModule, MatFormFieldModule, MatInputModule, MatTableModule, TranslatePipe],
  template: `
    <mat-card>
      <mat-card-header><h2 mat-card-title>{{ 'Departments' | t }}</h2></mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="save()">
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Name of the department' | t }}</mat-label>
            <input matInput maxlength="100" formControlName="name" />
          </mat-form-field>
          <button mat-flat-button type="submit">{{ (editing() ? 'Rename department' : 'Add department') | t }}</button>
          @if (editing()) {
            <button mat-button type="button" (click)="edit(null)">{{ 'Cancel' | t }}</button>
          }
        </form>
        <p class="muted">{{ 'People choose one of these when they create their account. A new name also changes for everybody in it.' | t }}</p>
        @if (store.departments().length > 0) {
          <table mat-table [dataSource]="store.departments()" class="data-table">
            <ng-container matColumnDef="name">
              <th mat-header-cell *matHeaderCellDef>{{ 'Department' | t }}</th>
              <td mat-cell [attr.data-label]="'Department' | t" *matCellDef="let department">{{ department.name }}</td>
            </ng-container>
            <ng-container matColumnDef="people">
              <th mat-header-cell *matHeaderCellDef>{{ 'People' | t }}</th>
              <td mat-cell [attr.data-label]="'People' | t" *matCellDef="let department">{{ department.people }}</td>
            </ng-container>
            <ng-container matColumnDef="actions">
              <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">{{ 'Actions' | t }}</span></th>
              <td mat-cell *matCellDef="let department">
                <button mat-button [attr.aria-label]="'Rename {name}' | t: { name: department.name }" (click)="edit(department)">{{ 'Rename' | t }}</button>
                @if (department.people === 0) {
                  <button mat-button class="danger" [attr.aria-label]="'Delete {name}' | t: { name: department.name }" (click)="remove(department)">{{ 'Delete' | t }}</button>
                }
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
  `
})
export class DepartmentsComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);
  private readonly snackBar = inject(MatSnackBar);
  readonly store = inject(DepartmentStore);

  readonly columns = ['name', 'people', 'actions'];
  /** The department in the form, or null for a new one. */
  readonly editing = signal<Department | null>(null);
  readonly form = inject(FormBuilder).nonNullable.group({ name: ['', [Validators.required, Validators.pattern(/\S/)]] });

  ngOnInit(): void {
    this.store.load().catch(() => undefined);
  }

  edit(department: Department | null): void {
    this.editing.set(department);
    this.form.reset({ name: department?.name ?? '' });
  }

  async save(): Promise<void> {
    if (this.form.invalid) {
      return;
    }

    const body = { name: this.form.getRawValue().name.trim() };
    const department = this.editing();
    await this.change(
      () => firstValueFrom(department ? this.http.put(`${URL}/${department.id}`, body) : this.http.post(URL, body)),
      'Department saved');
  }

  async remove({ id }: Department): Promise<void> {
    await this.change(() => firstValueFrom(this.http.delete(`${URL}/${id}`)), 'Department deleted');
  }

  private async change(work: () => Promise<unknown>, done: Text): Promise<void> {
    try {
      await work();
      this.edit(null);
      this.snackBar.open(this.i18n.t(done), this.i18n.t('Close'), { duration: 2500 });
      await this.store.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Something went wrong'), this.i18n.t('Close'), { duration: 4000 });
    }
  }
}
