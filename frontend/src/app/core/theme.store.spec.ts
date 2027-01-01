import { TestBed } from '@angular/core/testing';
import { ThemeStore } from './theme.store';

describe('ThemeStore', () => {
  beforeEach(() => {
    localStorage.clear();
    delete document.body.dataset['theme'];
  });

  afterEach(() => {
    localStorage.clear();
  });

  it('defaults to light and cycles light -> dark -> system -> light while persisting', () => {
    const store = TestBed.inject(ThemeStore);
    expect(store.mode()).toBe('light');
    expect(document.body.dataset['theme']).toBe('light');

    store.cycle();
    expect(store.mode()).toBe('dark');
    expect(localStorage.getItem('leave_theme')).toBe('dark');
    expect(document.body.style.colorScheme).toBe('dark');

    store.cycle();
    expect(store.mode()).toBe('system');
    expect(localStorage.getItem('leave_theme')).toBe('system');
    expect(document.body.style.colorScheme).toBe('light dark');

    store.cycle();
    expect(store.mode()).toBe('light');
    expect(localStorage.getItem('leave_theme')).toBe('light');
  });

  it('restores saved theme mode on initialization', () => {
    localStorage.setItem('leave_theme', 'dark');
    const store = TestBed.inject(ThemeStore);
    expect(store.mode()).toBe('dark');
    expect(document.body.dataset['theme']).toBe('dark');
  });
});
