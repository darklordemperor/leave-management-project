import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { API_BASE_URL } from './api';
import { AuthStore } from './auth.store';
import { NotificationStore } from './notification.store';

describe('NotificationStore', () => {
  let store: NotificationStore;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: AuthStore, useValue: { accessToken: () => null } }
      ]
    });
    store = TestBed.inject(NotificationStore);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('loads notifications, marks one read, and marks all read', async () => {
    const loadPromise = store.load();
    httpMock.expectOne(`${API_BASE_URL}/api/notifications`).flush({
      success: true,
      data: {
        items: [
          { id: 'n1', message: 'Approved', type: 'RequestApproved', isRead: false, createdAt: '2027-01-01T00:00:00Z' },
          { id: 'n2', message: 'Rejected', type: 'RequestRejected', isRead: false, createdAt: '2027-01-01T00:00:00Z' }
        ],
        nextCursor: null,
        unreadCount: 2
      }
    });
    await loadPromise;

    expect(store.notifications()).toHaveLength(2);
    expect(store.unreadCount()).toBe(2);

    const readOne = store.markRead('n1');
    httpMock.expectOne(`${API_BASE_URL}/api/notifications/n1/read`).flush({ success: true, data: null });
    await readOne;

    expect(store.unreadCount()).toBe(1);
    expect(store.notifications().find((n) => n.id === 'n1')?.isRead).toBe(true);

    const readAll = store.markAllRead();
    httpMock.expectOne(`${API_BASE_URL}/api/notifications/read-all`).flush({ success: true, data: null });
    await readAll;

    expect(store.unreadCount()).toBe(0);
    expect(store.notifications().every((n) => n.isRead)).toBe(true);
  });
});
