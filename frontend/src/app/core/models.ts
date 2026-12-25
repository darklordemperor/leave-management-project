export type UserRole = 'HRAdmin' | 'Manager' | 'Employee';
export type LeaveType = 'Annual' | 'Sick' | 'Personal';
export type LeaveStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled' | 'Expired';
export type NotificationType = 'RequestApproved' | 'RequestRejected' | 'RequestCancelled' | 'RequestExpired';

export interface AuthSession {
  accessToken: string;
  refreshToken: string;
  username: string;
  role: UserRole;
  userId: string;
}

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
}

export interface ApiResponse<T> {
  success: boolean;
  data: T | null;
  message?: string | null;
  code?: string | null;
}

/** One page of a list. The cursor gets the next page, and is null on the last one. */
export interface Page<T> {
  items: T[];
  nextCursor: string | null;
}

export interface LeaveRequest {
  id: string;
  employeeId: string;
  employeeName: string;
  leaveType: LeaveType;
  startDate: string;
  endDate: string;
  /** What the request costs. Weekends are free, but older requests paid for them. */
  days: number;
  reason: string;
  status: LeaveStatus;
  rejectionReason?: string | null;
  createdAt: string;
  updatedAt: string;
  expiresAt: string;
  version: number;
}

export interface NotificationItem {
  id: string;
  message: string;
  type: NotificationType;
  isRead: boolean;
  createdAt: string;
  leaveRequestId?: string | null;
}

export interface NotificationPage extends Page<NotificationItem> {
  unreadCount: number;
}

export interface AdminUser {
  id: string;
  username: string;
  role: UserRole;
  firstName?: string | null;
  lastName?: string | null;
  department?: string | null;
  managerUsername?: string | null;
  createdAt: string;
}

export interface ActivityLog {
  id: string;
  action: 'LeaveRequested' | 'LeaveUpdated' | 'LeaveApproved' | 'LeaveRejected';
  actorUserId: string;
  actorUsername: string;
  message: string;
  createdAt: string;
  leaveRequestId?: string | null;
}

export interface TeamLeaveLimit {
  /** Null for no limit. */
  maxAwayPerDay: number | null;
}

export interface LeaveAvailability extends TeamLeaveLimit {
  annualDaysLeft: number;
  sickDaysLeft: number;
  fullDays: string[];
}
