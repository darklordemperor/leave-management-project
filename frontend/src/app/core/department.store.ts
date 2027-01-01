import { HttpClient } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from './api';
import { ApiResponse, Department } from './models';

/** The departments that HR keeps. */
@Injectable({ providedIn: 'root' })
export class DepartmentStore {
  private readonly http = inject(HttpClient);

  readonly departments = signal<Department[]>([]);

  async load(): Promise<void> {
    const response = await firstValueFrom(this.http.get<ApiResponse<Department[]>>(`${API_BASE_URL}/api/departments`));
    this.departments.set(response.data ?? []);
  }
}
