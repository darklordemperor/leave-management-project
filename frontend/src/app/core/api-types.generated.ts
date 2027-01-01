/* eslint-disable */
// Auto-generated from OpenAPI v1. Do not edit manually.

export interface AdminResetPasswordRequest {
  newPassword: string;
}

export interface ApproveLeaveRequest {
  id: string;
  version: number;
}

export interface ApproveLeaveRequestsRequest {
  requests: (ApproveLeaveRequest)[];
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

export interface ChangeUserRoleRequest {
  role: string;
  managerUsername?: string | null;
  replacementManagerUsername?: string | null;
}

export interface ConfirmEmailRequest {
  code: string | null;
}

export interface CreateDelegationRequest {
  delegateUsername: string;
  startDate: string;
  endDate: string;
}

export interface CreateInvitationRequest {
  role: string;
  managerUsername?: string | null;
  expiresInDays?: number | null;
  name?: string | null;
}

export interface CreateLeaveRequestRequest {
  leaveType: string;
  startDate: string;
  endDate: string;
  reason: string;
  halfDay?: string | null;
  employeeId?: string | null;
}

export interface CreateLeaveTypeRequest {
  name: string;
  thaiName: string;
  defaultDays: number | null;
  minNoticeDays: number;
  attachmentThresholdDays: number;
  countsForTeamLimit: boolean;
}

export interface CreatePublicHolidayRequest {
  date: string;
  name: string;
}

export interface DisableTwoFactorRequest {
  currentPassword: string | null;
  code: string | null;
}

export interface EnableTwoFactorRequest {
  code: string | null;
}

export interface ForgotPasswordRequest {
  username: string;
}

export type IFormFile = string;

export interface LoginRequest {
  username: string;
  password: string;
  newPassword?: string | null;
  code?: string | null;
}

export interface RegisterRequest {
  username: string;
  password: string;
  registerKey: string;
  role: string;
  firstName: string;
  lastName: string;
  department: string;
  managerUsername?: string | null;
}

export interface RejectLeaveRequestRequest {
  rejectionReason: string;
  version?: number | null;
}

export interface RequestCancellationRequest {
  reason: string;
}

export interface ResetPasswordRequest {
  token: string;
  newPassword: string;
}

export interface RunRolloverRequest {
  year: number;
  annualEntitlement?: number;
  sickEntitlement?: number;
  maxCarryOverDays?: number;
}

export interface SetLastWorkingDayRequest {
  lastWorkingDay: string | null;
  replacementManagerUsername?: string | null;
}

export interface SetUpTwoFactorRequest {
  currentPassword: string | null;
}

export interface SetUserStatusRequest {
  isActive: boolean;
  replacementManagerUsername?: string | null;
}

export interface TeamLeaveLimit {
  maxAwayPerDay: number | null;
}

export interface UpdateEmployeeBalanceRequest {
  annualLeaveBalance: number;
  sickLeaveBalance: number;
  otherLeaveBalances?: Record<string, unknown> | null;
}

export interface UpdateEmployeeManagerRequest {
  managerUsername: string | null;
}

export interface UpdateLeavePolicyRequest {
  defaultAnnualDays: number;
  defaultSickDays: number;
  annualMinNoticeDays: number;
  sickAttachmentThresholdDays: number;
  prorateFirstYear?: boolean | null;
  carryOverExpiry?: string | null;
  attachmentRetentionMonths?: number | null;
  notificationRetentionMonths?: number | null;
}

export interface UpdateLeaveRequestRequest {
  leaveType: string;
  startDate: string;
  endDate: string;
  reason: string;
  version: number;
  halfDay?: string | null;
}

export interface UpdateLeaveTypeRequest {
  thaiName: string;
  defaultDays: number | null;
  minNoticeDays: number;
  attachmentThresholdDays: number;
  countsForTeamLimit: boolean;
  isActive: boolean;
}

export interface UpdateNotificationPreferenceRequest {
  emailEnabled: boolean;
  emailAddress: string | null;
  language?: string | null;
  currentPassword?: string | null;
}

export interface UpdateUserProfileRequest {
  firstName: string;
  lastName: string;
  department: string;
}

export interface UpdateWorkingDaysRequest {
  workingDays: (string)[];
}
