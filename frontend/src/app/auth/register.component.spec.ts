import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RegisterComponent } from './register.component';

describe('RegisterComponent', () => {
  it('checks the invitation first, and then asks only for what HR did not say', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(RegisterComponent);
    await fixture.whenStable();
    const page: HTMLElement = fixture.nativeElement;
    const form = fixture.componentInstance.form;
    const submit = () => page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    const url = '/api/auth/invitation';

    submit();
    http.expectNone(url);
    form.patchValue({ registerKey: ' wrong ' });
    submit();
    const refused = http.expectOne(url);
    expect(refused.request.body).toEqual({ registerKey: 'wrong' });
    refused.flush({ success: false, code: 'INVALID_INVITATION' }, { status: 400, statusText: 'Bad Request' });
    await vi.waitFor(() => expect(page.querySelector('[role=alert]')?.textContent).toContain('wrong, used, or expired'));
    await fixture.whenStable();

    form.patchValue({ registerKey: 'INV-1' });
    submit();
    http.expectOne(url).flush({
      success: true, data: { role: 'Employee', name: 'Eli Employee', hasManager: true, departments: ['Finance', 'Operations'] }
    });
    await vi.waitFor(() => expect(page.textContent).toContain('This invitation is for Eli Employee.'));
    await fixture.whenStable();
    expect(page.textContent).toContain('You join as: Employee');
    expect(page.textContent).not.toContain('Manager username');
    // Nothing is wrong yet
    expect(page.querySelector('mat-error')).toBeNull();

    page.querySelector<HTMLElement>('mat-select')!.click();
    await fixture.whenStable();
    const options = [...document.querySelectorAll<HTMLElement>('mat-option')];
    expect(options.map((option) => option.textContent?.trim())).toEqual(['Finance', 'Operations']);
    options[1].click();
    form.patchValue({ firstName: 'Eli', lastName: 'Employee', username: 'eli', password: 'Employee@123' });
    submit();
    expect(http.expectOne('/api/auth/register').request.body).toMatchObject({
      registerKey: 'INV-1', role: 'Employee', department: 'Operations', username: 'eli'
    });
  });
});
