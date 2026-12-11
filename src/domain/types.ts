export enum AppSection {
  LiveCheckIn = 'LiveCheckIn',
  Members = 'Members',
  Reports = 'Reports',
  Settings = 'Settings',
}

export enum AttendanceStatus {
  Allowed = 'Allowed',
  DeniedExpired = 'Denied_Expired',
  DeniedInactive = 'Denied_Inactive',
}

export enum PaymentMethod {
  Cash = 'Cash',
  Electronic = 'Electronic',
}

export enum MemberFilterStatus {
  All = 'All',
  Active = 'Active',
  Expired = 'Expired',
  ExpiringSoon = 'ExpiringSoon',
}

export enum CheckInVisualState {
  Idle = 'Idle',
  Allowed = 'Allowed',
  Denied = 'Denied',
}

export interface SubscriptionPlan {
  id: number;
  name: string;
  durationDays: number;
  defaultPrice: number;
  isActive: boolean;
}

export interface SubscriptionPlanOption {
  id: number;
  name: string;
  durationDays: number;
  defaultPrice: number;
  isCustom: boolean;
}

export interface Member {
  id: number;
  fullName: string;
  phoneNumber: string;
  fingerprintTemplate: string;
  registrationDate: string; // ISO datetime
  subscriptionType: string;
  subscriptionPrice: number;
  startDate: string; // YYYY-MM-DD
  expiryDate: string; // YYYY-MM-DD
  isActive: boolean;
  createdAt: string; // ISO datetime
}

export interface Payment {
  id: number;
  memberId: number;
  subscriptionType: string;
  amount: number;
  paymentDate: string; // ISO datetime
  previousExpiryDate: string | null; // YYYY-MM-DD
  newExpiryDate: string; // YYYY-MM-DD
  paymentMethod: PaymentMethod;
  note: string | null;
}

export interface PaymentDetail extends Payment {
  memberName: string;
  phoneNumber: string;
}

export interface AttendanceLog {
  id: number;
  memberId: number;
  scanTime: string; // ISO datetime
  status: AttendanceStatus;
  note: string | null;
}

export interface AttendanceLogDetail extends AttendanceLog {
  memberName: string;
  phoneNumber: string;
  subscriptionType: string;
  expiryDate: string;
}

export interface DashboardKpis {
  todayCheckInsCount: number;
  activeMembersCount: number;
  expiredMembersCount: number;
  expiringSoonCount: number;
}

export interface RevenueSummary {
  todayRevenue: number;
  monthRevenue: number;
  filteredPeriodRevenue: number;
  cashRevenue: number;
  electronicRevenue: number;
  transactionCount: number;
}

export interface BackupSnapshot {
  id: string;
  fileName: string;
  createdAt: string; // ISO datetime
  sizeBytes: number;
  payloadJson: string;
}

export interface GymDatabaseState {
  schemaVersion: number;
  nextIds: {
    member: number;
    plan: number;
    payment: number;
    attendance: number;
  };
  plans: SubscriptionPlan[];
  members: Member[];
  payments: Payment[];
  attendanceLogs: AttendanceLog[];
}
