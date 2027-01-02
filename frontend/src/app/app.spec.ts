import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { Location } from '@angular/common';
import { Component } from '@angular/core';
import { provideRouter, Router } from '@angular/router';
import { App } from './app';
import { AuthStore } from './core/auth.store';
import { AuthSession, UserRole } from './core/models';

@Component({ template: 'The page' })
class Page {}

describe('App', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideHttpClient(),
        provideRouter([{ path: '**', component: Page }])
      ]
    }).compileComponents();
  });

  it('should create the app', () => {
    const fixture = TestBed.createComponent(App);
    const app = fixture.componentInstance;
    expect(app).toBeTruthy();
  });

  it('should render app brand', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector('.brand')?.textContent).toContain('Leave Management');
  });

  it.each([
    ['/admin/users?from=mail', true],
    ['/auth/login', false]
  ])('shows a skeleton while %s opens: %s', async (path, expected) => {
    vi.spyOn(TestBed.inject(Location), 'path').mockReturnValue(path);
    const fixture = TestBed.createComponent(App);
    const page: HTMLElement = fixture.nativeElement;
    await fixture.whenStable();
    expect(page.querySelector('app-page-skeleton') !== null).toBe(expected);
    // Nobody knows yet whether that is needed
    expect(page.querySelector('.sign-in') === null).toBe(expected);

    await TestBed.inject(Router).navigateByUrl(path);
    await fixture.whenStable();
    expect(page.querySelector('app-page-skeleton')).toBeNull();
    expect(page.textContent).toContain('The page');
  });

  it.each<[UserRole | null, string[]]>([
    ['Employee', ['Dashboard', 'Calendar', 'My leave']],
    ['Manager', ['Dashboard', 'Calendar', 'My leave', 'Team requests']],
    ['HRAdmin', ['Dashboard', 'Calendar', 'Administration', 'Leave requests']],
    [null, []]
  ])('shows %s only the own pages', async (role, expected) => {
    TestBed.inject(AuthStore).session.set(role && { username: 'ada', role } as AuthSession);
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const page: HTMLElement = fixture.nativeElement;

    expect([...page.querySelectorAll('nav a')].map((link) => link.textContent?.trim())).toEqual(expected);
    // On small screens the menu button is the only way to the pages
    expect(page.querySelector('button[aria-label="Menu"]') !== null).toBe(role !== null);
  });
});
