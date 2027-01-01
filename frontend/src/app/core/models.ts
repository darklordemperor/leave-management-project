export * from './api-types.generated';

export type UserRole = 'HRAdmin' | 'Manager' | 'Employee';
/** The name of a leave type: Annual, Sick, Personal, or one that HR added. */
export type LeaveType = string;
export type HalfDayPart = 'Full' | 'Morning' | 'Afternoon';
export type LeaveStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled' | 'Expired';
export type NotificationType =
  | 'RequestApproved'
  | 'RequestRejected'
  | 'RequestCancelled'
  | 'RequestExpired'
  | 'PendingReminder'
  | 'CancellationRequested'
  | 'CancellationApproved'
  | 'CancellationDeclined'
  | 'LeaveRecorded'
  | 'LeaveRecordCancelled'
  | 'LeaveDaysReturned';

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
  /** What the request costs. Weekends and public holidays are free; half-day costs 0.5. */
  days: number;
  halfDay?: HalfDayPart;
  reason: string;
  status: LeaveStatus;
  rejectionReason?: string | null;
  createdAt: string;
  updatedAt: string;
  expiresAt: string;
  version: number;
  attachmentCount?: number;
  /** The leave policy wants a file before a manager can approve it. */
  attachmentRequired?: boolean;
  /** Set while the manager has to decide whether approved leave is cancelled. */
  cancellationRequestedAt?: string | null;
  cancellationReason?: string | null;
  /** HR entered it for the employee, and can cancel it again. */
  recordedByHr?: boolean;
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
  annualLeaveBalance?: number | null;
  sickLeaveBalance?: number | null;
  /** Balances of the leave types that HR added, by name. */
  otherLeaveBalances?: Record<string, number> | null;
  isActive?: boolean;
  isLockedOut?: boolean;
  hasTwoFactor?: boolean;
}

export interface ActivityLog {
  id: string;
  action:
    | 'LeaveRequested'
    | 'LeaveUpdated'
    | 'LeaveApproved'
    | 'LeaveRejected'
    | 'LeaveCancelled'
    | 'LeaveExpired'
    | 'EmployeeManagerChanged'
    | 'EmployeeBalanceAdjusted'
    | 'YearlyRolloverCompleted'
    | 'UserDeactivated'
    | 'UserReactivated'
    | 'CancellationRequested'
    | 'CancellationDeclined'
    | 'LeaveRecorded'
    | 'ProfileChanged'
    | 'SettingsChanged'
    | 'LeaveDaysReturned';
  actorUserId: string;
  actorUsername: string;
  message: string;
  createdAt: string;
  leaveRequestId?: string | null;
}

export interface Invitation {
  id: string;
  code: string;
  role: 'Manager' | 'Employee';
  managerUsername?: string | null;
  createdAt: string;
  expiresAt: string;
  usedAt?: string | null;
}

export interface PublicHoliday {
  id: string;
  date: string;
  name: string;
  createdAt: string;
  /** Requests that cost less now. Only in the answer to adding it. */
  leaveAdjusted?: number;
}

export interface TeamCalendarEntry {
  id: string;
  employeeId: string;
  employeeName: string;
  /** 'Away' for colleagues: only managers and HR admins see what it is. */
  leaveType: LeaveType;
  startDate: string;
  endDate: string;
  days: number;
  halfDay: HalfDayPart;
  status: LeaveStatus;
}

export interface TeamCalendarResponse {
  entries: TeamCalendarEntry[];
  holidays: PublicHoliday[];
}

export interface YearlyRollover {
  id: string;
  year: number;
  annualEntitlement: number;
  sickEntitlement: number;
  maxCarryOverDays: number;
  employeesUpdated: number;
  executedAt: string;
}

export interface NotificationPreference {
  emailEnabled: boolean;
  emailAddress?: string | null;
  language?: 'en' | 'th';
  /** Password reset links only go to a confirmed address. */
  emailConfirmed?: boolean;
}

export interface TwoFactorStatus {
  enabled: boolean;
  recoveryCodesLeft: number;
}

export interface TwoFactorSetup {
  secret: string;
  uri: string;
}

export interface LeaveAttachment {
  id: string;
  leaveRequestId: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  createdAt: string;
}

export interface ManagerDelegation {
  id: string;
  managerId: string;
  delegateManagerId: string;
  delegateUsername: string;
  startDate: string;
  endDate: string;
  createdAt: string;
}

export interface LeavePolicy {
  defaultAnnualDays: number;
  defaultSickDays: number;
  annualMinNoticeDays: number;
  sickAttachmentThresholdDays: number;
  /** Who joins during a year gets the annual days of the months that are left. */
  prorateFirstYear?: boolean;
  updatedAt: string;
}

export interface CalendarFeedToken {
  token: string;
  feedPath: string;
}

export interface AnalyticsSummary {
  year: number;
  totalRequests: number;
  approvedRequests: number;
  rejectedRequests: number;
  pendingRequests: number;
  averageApprovalHours: number;
  byMonth: { month: number; requests: number; totalDays: number }[];
  byDepartment: { department: string; requests: number; totalDays: number }[];
  byType: { leaveType: string; requests: number; totalDays: number }[];
}

export interface LoginAttempt {
  id: string;
  username: string;
  succeeded: boolean;
  failureReason?: string | null;
  ipAddress?: string | null;
  createdAt: string;
}

export interface TeamLeaveLimit {
  /** Null for no limit. */
  maxAwayPerDay: number | null;
}

export interface LeaveAvailability extends TeamLeaveLimit {
  annualDaysLeft: number;
  sickDaysLeft: number;
  fullDays: string[];
  holidays?: string[];
  /** Balances of the leave types that HR added, by name. A type without a balance is missing. */
  otherDaysLeft?: Record<string, number> | null;
  /** The year of these balances. */
  balanceYear?: number;
  /** Leave in a later year uses the days of that year. */
  upcomingYears?: LeaveYearBalance[] | null;
}

export interface LeaveYearBalance {
  year: number;
  annualDaysLeft: number;
  sickDaysLeft: number;
  otherDaysLeft: Record<string, number>;
}

export interface LeaveBalanceChange {
  id: string;
  createdAt: string;
  year: number;
  leaveType: LeaveType;
  /** Negative for days that were taken. */
  days: number;
  /** Null for a year that has not started. */
  daysLeft: number | null;
  reason: 'Opening' | 'Entitlement' | 'CarriedOver' | 'LeaveTaken' | 'LeaveReturned' | 'HolidayReturned' | 'AdjustedByHr';
  actorUsername: string;
  leaveRequestId?: string | null;
}

export interface LeaveTypeRules {
  name: LeaveType;
  thaiName: string;
  /** Null for a type without a balance. */
  defaultDays: number | null;
  minNoticeDays: number;
  attachmentThresholdDays: number;
  countsForTeamLimit: boolean;
  isActive: boolean;
  /** Follows the leave policy. */
  builtIn: boolean;
}
