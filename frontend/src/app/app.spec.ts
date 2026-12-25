import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { AuthStore } from './core/auth.store';
import { AuthSession, UserRole } from './core/models';

describe('App', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideHttpClient(),
        provideRouter([])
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

  it.each<[UserRole | null, string[]]>([
    ['Employee', ['Dashboard', 'My leave']],
    ['Manager', ['Dashboard', 'Team requests']],
    ['HRAdmin', ['Dashboard', 'Users']],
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
