import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideNativeDateAdapter } from '@angular/material/core';
import { DepartmentStore } from '../core/department.store';
import { BlockedPeriodsComponent } from './blocked-periods.component';
import { DepartmentsComponent } from './departments.component';

describe('Departments and days without leave', () => {
  const ops = { id: 'd1', name: 'Ops', people: 3 };
  const setup = () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideNativeDateAdapter()] });
    return TestBed.inject(HttpTestingController);
  };

  it('renames a department, and deletes only an empty one', async () => {
    const http = setup();
    const fixture = TestBed.createComponent(DepartmentsComponent);
    fixture.detectChanges();
    const page: HTMLElement = fixture.nativeElement;
    const list = (items: object[]) => vi.waitFor(() =>
      http.expectOne({ method: 'GET', url: '/api/departments' }).flush({ success: true, data: items }));
    await list([ops, { id: 'd2', name: 'Old', people: 0 }]);
    await vi.waitFor(() => expect(page.querySelectorAll('tbody tr')).toHaveLength(2));
    expect(page.querySelector('button[aria-label="Delete Ops"]')).toBeNull();

    page.querySelector<HTMLButtonElement>('button[aria-label="Rename Ops"]')!.click();
    fixture.componentInstance.form.setValue({ name: ' Operations ' });
    page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    const renamed = http.expectOne({ method: 'PUT', url: '/api/departments/d1' });
    expect(renamed.request.body).toEqual({ name: 'Operations' });
    renamed.flush({ success: true, data: null });
    await list([{ ...ops, name: 'Operations' }, { id: 'd2', name: 'Old', people: 0 }]);
    await vi.waitFor(() => expect(page.textContent).toContain('Operations'));

    page.querySelector<HTMLButtonElement>('button[aria-label="Delete Old"]')!.click();
    http.expectOne({ method: 'DELETE', url: '/api/departments/d2' }).flush({ success: true, data: null });
    await list([ops]);
    await vi.waitFor(() => expect(page.querySelectorAll('tbody tr')).toHaveLength(1));
  });

  it('blocks days for everybody or one department, and allows them again', async () => {
    const http = setup();
    TestBed.inject(DepartmentStore).departments.set([ops]);
    const fixture = TestBed.createComponent(BlockedPeriodsComponent);
    fixture.detectChanges();
    const page: HTMLElement = fixture.nativeElement;
    const url = '/api/blocked-periods';
    const period = { id: 'b1', startDate: '2027-12-20', endDate: '2027-12-31', department: null, reason: 'Year end' };
    const list = (items: object[]) => vi.waitFor(() => http.expectOne({ method: 'GET', url }).flush({ success: true, data: items }));
    await list([]);

    const add = (department: string) => {
      fixture.componentInstance.form.setValue({ startDate: period.startDate, endDate: period.endDate, department, reason: ' Year end ' });
      page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
      return http.expectOne({ method: 'POST', url });
    };
    const forOps = add('Ops');
    expect(forOps.request.body).toMatchObject({ department: 'Ops', reason: 'Year end' });
    forOps.flush({ success: false, message: 'There is no such department' }, { status: 400, statusText: 'Bad Request' });
    await vi.waitFor(() => expect(document.body.textContent).toContain('There is no such department'));
    const forAll = add('');
    expect(forAll.request.body).toMatchObject({ department: null, startDate: '2027-12-20' });
    forAll.flush({ success: true, data: period });
    await list([period]);
    await vi.waitFor(() => expect(page.querySelector('tbody')?.textContent).toContain('Everybody'));
    expect(fixture.componentInstance.form.value.reason).toBe('');

    page.querySelector<HTMLButtonElement>('button[aria-label="Allow leave again: Year end"]')!.click();
    http.expectOne({ method: 'DELETE', url: `${url}/b1` }).flush({ success: true, data: null });
    await list([]);
    await vi.waitFor(() => expect(page.querySelector('tbody')).toBeNull());
  });
});
