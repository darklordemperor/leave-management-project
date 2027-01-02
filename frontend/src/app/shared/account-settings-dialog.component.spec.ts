import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MatDialogRef } from '@angular/material/dialog';
import { AuthStore } from '../core/auth.store';
import { AuthSession } from '../core/models';
import { AccountSettingsDialogComponent } from './account-settings-dialog.component';

describe('AccountSettingsDialogComponent', () => {
  it('wants the password only when the email address changes', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: MatDialogRef, useValue: {} }]
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(AccountSettingsDialogComponent);
    fixture.detectChanges();
    http.expectOne('/api/auth/sessions').flush({ success: true, data: [] });
    const page: HTMLElement = fixture.nativeElement;
    const url = '/api/notifications/preferences';
    http.expectOne(url).flush({ success: true, data: { emailEnabled: true, emailAddress: 'eli@example.com', language: 'en' } });
    const email = page.querySelector<HTMLInputElement>('input[type=email]')!;
    // Until then the answer would take the place of what somebody types
    expect(email.disabled).toBe(true);
    await vi.waitFor(() => expect(email.value).toBe('eli@example.com'));
    const save = async () => {
      page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
      await fixture.whenStable();
      return http.expectOne({ method: 'PUT', url });
    };

    await fixture.whenStable();
    expect(page.textContent).not.toContain('Needed to change the email address.');
    const unchanged = await save();
    expect(unchanged.request.body.currentPassword).toBeNull();
    unchanged.flush({ success: true, data: null });

    email.value = 'new@example.com';
    email.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    expect(page.textContent).toContain('Needed to change the email address.');
    fixture.componentInstance.prefForm.controls.currentPassword.setValue('Employee@123');
    await vi.waitFor(() => expect(fixture.componentInstance.savingPref()).toBe(false));
    await fixture.whenStable();
    const changed = await save();
    expect(changed.request.body).toMatchObject({ emailAddress: 'new@example.com', currentPassword: 'Employee@123' });
    changed.flush({ success: true, data: null });
    await vi.waitFor(() => expect(page.textContent).not.toContain('Needed to change the email address.'));
  });

  it('confirms the address with the code from the email', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: MatDialogRef, useValue: {} }]
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(AccountSettingsDialogComponent);
    fixture.detectChanges();
    http.expectOne('/api/auth/sessions').flush({ success: true, data: [] });
    const page: HTMLElement = fixture.nativeElement;
    http.expectOne('/api/notifications/preferences').flush({
      success: true, data: { emailEnabled: false, emailAddress: 'eli@example.com', language: 'en', emailConfirmed: false }
    });
    await vi.waitFor(() => expect(page.querySelector('.confirm')).not.toBeNull());

    const code = page.querySelector<HTMLInputElement>('input[autocomplete=one-time-code]')!;
    code.value = '123456';
    code.dispatchEvent(new Event('input'));
    page.querySelector<HTMLButtonElement>('.confirm button[type=submit]')!.click();
    const request = http.expectOne('/api/notifications/preferences/confirm-email');
    expect(request.request.body).toEqual({ code: '123456' });
    request.flush({ success: true, data: null });

    await vi.waitFor(() => expect(page.textContent).toContain('Email address confirmed'));
    expect(page.querySelector('.confirm')).toBeNull();
  });

  it.each([['Employee', false], ['Manager', true], ['HRAdmin', true]] as const)('lets %s choose a summary email: %s', async (role, expected) => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: MatDialogRef, useValue: {} }]
    });
    TestBed.inject(AuthStore).session.set({ username: 'ada', role } as AuthSession);
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(AccountSettingsDialogComponent);
    fixture.detectChanges();
    const url = '/api/notifications/preferences';
    http.expectOne(url).flush({ success: true, data: { emailEnabled: false, emailAddress: 'a@example.com', language: 'en', summaryEmail: 'Weekly' } });
    const page: HTMLElement = fixture.nativeElement;
    await vi.waitFor(() => expect(fixture.componentInstance.prefForm.value.summaryEmail).toBe('Weekly'));
    await fixture.whenStable();
    expect(page.textContent?.includes('Summary email')).toBe(expected);

    page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    // Nobody loses a choice by saving something else
    expect(http.expectOne({ method: 'PUT', url }).request.body).toMatchObject({ summaryEmail: 'Weekly' });
  });
});
