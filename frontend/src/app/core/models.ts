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

export interface LeaveRequest {
  id: string;
  employeeId: string;
  leaveType: LeaveType;
  startDate: string;
  endDate: string;
  reason: string;
  status: LeaveStatus;
  rejectionReason?: string | null;
  createdAt: string;
  updatedAt: string;
  expiresAt: string;
}

export interface NotificationItem {
  id: string;
  message: string;
  type: NotificationType;
  isRead: boolean;
  createdAt: string;
  leaveRequestId?: string | null;
}
