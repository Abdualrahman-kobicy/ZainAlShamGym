import { addDaysToIsoDate, toIsoDate } from '../domain/gymLogic';
import {
  AttendanceStatus,
  BackupSnapshot,
  GymDatabaseState,
  PaymentMethod,
} from '../domain/types';

const DB_STORAGE_KEY = 'zain_al_sham_gym_db_v1';
const BACKUPS_STORAGE_KEY = 'zain_al_sham_gym_backups_v1';
const MAX_BACKUPS = 30;

export function createSeedDatabase(today = new Date()): GymDatabaseState {
  const todayIso = toIsoDate(today);
  const yesterdayIso = addDaysToIsoDate(todayIso, -1);
  const fiveDaysAgoIso = addDaysToIsoDate(todayIso, -5);
  const tenDaysAgoIso = addDaysToIsoDate(todayIso, -10);
  const fortyDaysAgoIso = addDaysToIsoDate(todayIso, -40);
  const twentyFiveDaysAgoIso = addDaysToIsoDate(todayIso, -25);

  return {
    schemaVersion: 1,
    nextIds: {
      member: 7,
      plan: 5,
      payment: 7,
      attendance: 8,
    },
    plans: [
      { id: 1, name: 'شهري (30 يوم)', durationDays: 30, defaultPrice: 150, isActive: true },
      { id: 2, name: '3 أشهر (90 يوم)', durationDays: 90, defaultPrice: 400, isActive: true },
      { id: 3, name: '6 أشهر (180 يوم)', durationDays: 180, defaultPrice: 750, isActive: true },
      { id: 4, name: 'سنوي (365 يوم)', durationDays: 365, defaultPrice: 1400, isActive: true },
    ],
    members: [
      {
        id: 1,
        fullName: 'أحمد محمود العلي',
        phoneNumber: '0933451289',
        fingerprintTemplate: 'ZKFP_TEMPLATE_001',
        registrationDate: `${tenDaysAgoIso}T10:15:00`,
        subscriptionType: 'شهري (30 يوم)',
        subscriptionPrice: 150,
        startDate: tenDaysAgoIso,
        expiryDate: addDaysToIsoDate(todayIso, 20),
        isActive: true,
        createdAt: `${tenDaysAgoIso}T10:15:00`,
      },
      {
        id: 2,
        fullName: 'خالد وليد المنصور',
        phoneNumber: '0944882103',
        fingerprintTemplate: 'ZKFP_TEMPLATE_002',
        registrationDate: `${twentyFiveDaysAgoIso}T16:40:00`,
        subscriptionType: '3 أشهر (90 يوم)',
        subscriptionPrice: 400,
        startDate: twentyFiveDaysAgoIso,
        expiryDate: addDaysToIsoDate(todayIso, 65),
        isActive: true,
        createdAt: `${twentyFiveDaysAgoIso}T16:40:00`,
      },
      {
        id: 3,
        fullName: 'سامر حسان الدمشقي',
        phoneNumber: '0955773412',
        fingerprintTemplate: 'ZKFP_TEMPLATE_003',
        registrationDate: `${addDaysToIsoDate(todayIso, -28)}T18:00:00`,
        subscriptionType: 'شهري (30 يوم)',
        subscriptionPrice: 150,
        startDate: addDaysToIsoDate(todayIso, -28),
        expiryDate: addDaysToIsoDate(todayIso, 2),
        isActive: true,
        createdAt: `${addDaysToIsoDate(todayIso, -28)}T18:00:00`,
      },
      {
        id: 4,
        fullName: 'طارق عماد الحمصي',
        phoneNumber: '0966219834',
        fingerprintTemplate: 'ZKFP_TEMPLATE_004',
        registrationDate: `${fortyDaysAgoIso}T12:30:00`,
        subscriptionType: 'شهري (30 يوم)',
        subscriptionPrice: 150,
        startDate: fortyDaysAgoIso,
        expiryDate: addDaysToIsoDate(todayIso, -10),
        isActive: true,
        createdAt: `${fortyDaysAgoIso}T12:30:00`,
      },
      {
        id: 5,
        fullName: 'عمر نبيل الشامي',
        phoneNumber: '0991445022',
        fingerprintTemplate: 'ZKFP_TEMPLATE_005',
        registrationDate: `${fiveDaysAgoIso}T11:20:00`,
        subscriptionType: '6 أشهر (180 يوم)',
        subscriptionPrice: 750,
        startDate: fiveDaysAgoIso,
        expiryDate: addDaysToIsoDate(todayIso, 175),
        isActive: false,
        createdAt: `${fiveDaysAgoIso}T11:20:00`,
      },
      {
        id: 6,
        fullName: 'يزن بسام الخطيب',
        phoneNumber: '0988310495',
        fingerprintTemplate: 'ZKFP_TEMPLATE_006',
        registrationDate: `${todayIso}T09:05:00`,
        subscriptionType: 'شهري (30 يوم)',
        subscriptionPrice: 150,
        startDate: todayIso,
        expiryDate: addDaysToIsoDate(todayIso, 30),
        isActive: true,
        createdAt: `${todayIso}T09:05:00`,
      },
    ],
    payments: [
      {
        id: 1,
        memberId: 4,
        subscriptionType: 'شهري (30 يوم)',
        amount: 150,
        paymentDate: `${fortyDaysAgoIso}T12:30:00`,
        previousExpiryDate: null,
        newExpiryDate: addDaysToIsoDate(todayIso, -10),
        paymentMethod: PaymentMethod.Cash,
        note: 'تسجيل جديد',
      },
      {
        id: 2,
        memberId: 3,
        subscriptionType: 'شهري (30 يوم)',
        amount: 150,
        paymentDate: `${addDaysToIsoDate(todayIso, -28)}T18:00:00`,
        previousExpiryDate: null,
        newExpiryDate: addDaysToIsoDate(todayIso, 2),
        paymentMethod: PaymentMethod.Cash,
        note: null,
      },
      {
        id: 3,
        memberId: 2,
        subscriptionType: '3 أشهر (90 يوم)',
        amount: 400,
        paymentDate: `${twentyFiveDaysAgoIso}T16:40:00`,
        previousExpiryDate: null,
        newExpiryDate: addDaysToIsoDate(todayIso, 65),
        paymentMethod: PaymentMethod.Electronic,
        note: 'حوالة شام كاش #4421',
      },
      {
        id: 4,
        memberId: 1,
        subscriptionType: 'شهري (30 يوم)',
        amount: 150,
        paymentDate: `${tenDaysAgoIso}T10:15:00`,
        previousExpiryDate: null,
        newExpiryDate: addDaysToIsoDate(todayIso, 20),
        paymentMethod: PaymentMethod.Cash,
        note: null,
      },
      {
        id: 5,
        memberId: 5,
        subscriptionType: '6 أشهر (180 يوم)',
        amount: 750,
        paymentDate: `${fiveDaysAgoIso}T11:20:00`,
        previousExpiryDate: null,
        newExpiryDate: addDaysToIsoDate(todayIso, 175),
        paymentMethod: PaymentMethod.Electronic,
        note: 'دفع إلكتروني — تم التجميد مؤقتاً للسفر',
      },
      {
        id: 6,
        memberId: 6,
        subscriptionType: 'شهري (30 يوم)',
        amount: 150,
        paymentDate: `${todayIso}T09:05:00`,
        previousExpiryDate: null,
        newExpiryDate: addDaysToIsoDate(todayIso, 30),
        paymentMethod: PaymentMethod.Cash,
        note: 'تسجيل اشتراك جديد',
      },
    ],
    attendanceLogs: [
      {
        id: 1,
        memberId: 1,
        scanTime: `${yesterdayIso}T17:20:10`,
        status: AttendanceStatus.Allowed,
        note: 'دخول مسموح (مطابقة 94)',
      },
      {
        id: 2,
        memberId: 2,
        scanTime: `${yesterdayIso}T18:05:44`,
        status: AttendanceStatus.Allowed,
        note: 'دخول مسموح (مطابقة 91)',
      },
      {
        id: 3,
        memberId: 4,
        scanTime: `${yesterdayIso}T19:12:03`,
        status: AttendanceStatus.DeniedExpired,
        note: 'دخول مرفوض - الاشتراك منتهي',
      },
      {
        id: 4,
        memberId: 6,
        scanTime: `${todayIso}T09:10:22`,
        status: AttendanceStatus.Allowed,
        note: 'دخول مسموح (مطابقة 96)',
      },
      {
        id: 5,
        memberId: 1,
        scanTime: `${todayIso}T10:35:15`,
        status: AttendanceStatus.Allowed,
        note: 'دخول مسموح (مطابقة 93)',
      },
      {
        id: 6,
        memberId: 3,
        scanTime: `${todayIso}T11:48:00`,
        status: AttendanceStatus.Allowed,
        note: 'دخول مسموح (مطابقة 89)',
      },
      {
        id: 7,
        memberId: 5,
        scanTime: `${todayIso}T12:15:30`,
        status: AttendanceStatus.DeniedInactive,
        note: 'دخول مرفوض - الحساب مجمّد',
      },
    ],
  };
}

export function loadDatabase(): GymDatabaseState {
  try {
    const raw = localStorage.getItem(DB_STORAGE_KEY);
    if (!raw) {
      const seed = createSeedDatabase();
      saveDatabase(seed);
      return seed;
    }
    const parsed = JSON.parse(raw) as GymDatabaseState;
    if (!parsed || !Array.isArray(parsed.members) || !Array.isArray(parsed.plans)) {
      const seed = createSeedDatabase();
      saveDatabase(seed);
      return seed;
    }
    return parsed;
  } catch {
    return createSeedDatabase();
  }
}

export function saveDatabase(state: GymDatabaseState): void {
  try {
    localStorage.setItem(DB_STORAGE_KEY, JSON.stringify(state));
  } catch {
    // Ignore storage quota errors in restricted browsing modes
  }
}

export function loadBackups(): BackupSnapshot[] {
  try {
    const raw = localStorage.getItem(BACKUPS_STORAGE_KEY);
    if (!raw) return [];
    const parsed = JSON.parse(raw) as BackupSnapshot[];
    return Array.isArray(parsed) ? parsed : [];
  } catch {
    return [];
  }
}

export function saveBackups(backups: BackupSnapshot[]): void {
  try {
    localStorage.setItem(BACKUPS_STORAGE_KEY, JSON.stringify(backups.slice(0, MAX_BACKUPS)));
  } catch {
    // Ignore storage quota errors
  }
}

export function createBackupSnapshot(db: GymDatabaseState, prefix = 'ZainAlShamGym_Backup'): BackupSnapshot {
  const now = new Date();
  const yyyy = now.getFullYear();
  const mm = String(now.getMonth() + 1).padStart(2, '0');
  const dd = String(now.getDate()).padStart(2, '0');
  const hh = String(now.getHours()).padStart(2, '0');
  const min = String(now.getMinutes()).padStart(2, '0');
  const sec = String(now.getSeconds()).padStart(2, '0');
  const fileName = `${prefix}_${yyyy}${mm}${dd}_${hh}${min}${sec}.json`;
  const payloadJson = JSON.stringify(db, null, 2);
  const sizeBytes = new Blob([payloadJson]).size;

  return {
    id: `${Date.now()}_${Math.random().toString(36).slice(2, 7)}`,
    fileName,
    createdAt: now.toISOString(),
    sizeBytes,
    payloadJson,
  };
}

export function parseBackupPayload(jsonText: string): GymDatabaseState {
  const parsed = JSON.parse(jsonText) as GymDatabaseState;
  if (
    !parsed ||
    !Array.isArray(parsed.members) ||
    !Array.isArray(parsed.plans) ||
    !Array.isArray(parsed.payments) ||
    !Array.isArray(parsed.attendanceLogs) ||
    !parsed.nextIds
  ) {
    throw new Error('صيغة ملف النسخة الاحتياطية غير صالحة.');
  }
  return parsed;
}
