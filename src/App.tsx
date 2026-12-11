import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  BarChart3,
  CheckCircle2,
  Menu,
  RefreshCw,
  Settings,
  Users,
  Volume2,
  VolumeX,
  X,
} from 'lucide-react';
import {
  AppSection,
  AttendanceStatus,
  BackupSnapshot,
  CheckInVisualState,
  GymDatabaseState,
  Member,
  SubscriptionPlan,
} from './domain/types';
import {
  buildRepeatEntryNotice,
  buildRepeatVisitLabel,
  computeDashboardKpis,
  getOverdueDays,
  getRemainingDays,
  isExpiringSoon,
  isSubscriptionValid,
  toIsoDate,
} from './domain/gymLogic';
import { audioAlertService } from './services/audioAlertService';
import {
  createBackupSnapshot,
  loadBackups,
  loadDatabase,
  parseBackupPayload,
  saveBackups,
  saveDatabase,
} from './services/gymStore';
import { DumbbellBrandLogo } from './components/FingerprintGraphic';
import { ActiveScanDisplay, LiveCheckInView } from './components/LiveCheckInView';
import { MembersDirectoryView } from './components/MembersDirectoryView';
import { ReportsLogsView } from './components/ReportsLogsView';
import { SettingsBackupView } from './components/SettingsBackupView';
import {
  RegisterMemberModal,
  RegisterMemberPayload,
} from './components/RegisterMemberModal';
import { EditMemberModal, EditMemberPayload } from './components/EditMemberModal';
import {
  RenewSubscriptionModal,
  RenewSubscriptionPayload,
} from './components/RenewSubscriptionModal';
import { ReEnrollFingerprintModal } from './components/ReEnrollFingerprintModal';
import { ConfirmDialog } from './components/ConfirmDialog';

const ALLOWED_AUTO_RESET_SECONDS = 7;
const DENIED_AUTO_RESET_SECONDS = 10;
const DUPLICATE_GUARD_MS = 60_000;

function createIdleDisplay(): ActiveScanDisplay {
  return {
    visualState: CheckInVisualState.Idle,
    primaryMessage: 'جاهز لاستقبال البصمة...',
    secondaryMessage: 'ضع إصبع اللاعب على قارئ البصمة للتحقق التلقائي أو تسجيل لاعب جديد',
    memberName: '',
    subscriptionType: '',
    expiryDateDisplay: '',
    daysMetricLabel: '',
    daysMetricValue: '',
    scanTimeDisplay: '',
    deniedMember: null,
    isRepeatEntryToday: false,
    repeatEntryNotice: null,
    autoResetRemainingSeconds: 0,
    autoResetTotalSeconds: 0,
  };
}

interface ConfirmState {
  title: string;
  message: string;
  confirmLabel?: string;
  danger?: boolean;
  onConfirm: () => void;
}

export function App() {
  const [db, setDb] = useState<GymDatabaseState>(() => loadDatabase());
  const [backups, setBackups] = useState<BackupSnapshot[]>(() => loadBackups());
  const [currentSection, setCurrentSection] = useState<AppSection>(AppSection.LiveCheckIn);
  const [mobileMenuOpen, setMobileMenuOpen] = useState(false);

  // Scanner connection & mute states
  const [isConnected, setIsConnected] = useState(true);
  const [isReconnecting, setIsReconnecting] = useState(false);
  const [connectionDetail, setConnectionDetail] = useState(
    'قارئ البصمة الافتراضي ZKTeco Live10R جاهز للعمل'
  );
  const [isMuted, setIsMuted] = useState(false);

  // Live clock
  const [now, setNow] = useState(() => new Date());
  const todayIso = toIsoDate(now);

  // Reception scan state
  const [scanDisplay, setScanDisplay] = useState<ActiveScanDisplay>(createIdleDisplay);
  const countdownIntervalRef = useRef<number | null>(null);

  // Toasts & banners
  const [liveToast, setLiveToast] = useState<{ message: string; isError: boolean } | null>(null);
  const [membersBanner, setMembersBanner] = useState<{ message: string; isError: boolean } | null>(
    null
  );
  const [settingsStatus, setSettingsStatus] = useState<{
    message: string;
    isError: boolean;
  } | null>(null);
  const liveToastTimerRef = useRef<number | null>(null);
  const membersBannerTimerRef = useRef<number | null>(null);

  // Modals
  const [registerModalState, setRegisterModalState] = useState<{
    open: boolean;
    initialStep: number;
    key: number;
  }>({ open: false, initialStep: 0, key: 0 });
  const [editingMember, setEditingMember] = useState<Member | null>(null);
  const [renewingContext, setRenewingContext] = useState<{
    member: Member;
    fromReceptionDenied: boolean;
  } | null>(null);
  const [reEnrollingMember, setReEnrollingMember] = useState<Member | null>(null);
  const [confirmState, setConfirmState] = useState<ConfirmState | null>(null);

  // Persist DB & Backups
  useEffect(() => {
    saveDatabase(db);
  }, [db]);

  useEffect(() => {
    saveBackups(backups);
  }, [backups]);

  // Sync audio mute
  useEffect(() => {
    audioAlertService.isMuted = isMuted;
  }, [isMuted]);

  // Live 1-second Arabic clock
  useEffect(() => {
    const id = window.setInterval(() => setNow(new Date()), 1000);
    return () => window.clearInterval(id);
  }, []);

  const clearCountdown = useCallback(() => {
    if (countdownIntervalRef.current !== null) {
      window.clearInterval(countdownIntervalRef.current);
      countdownIntervalRef.current = null;
    }
  }, []);

  const resetToIdle = useCallback(() => {
    clearCountdown();
    setScanDisplay(createIdleDisplay());
  }, [clearCountdown]);

  const startAutoResetCountdown = useCallback(
    (seconds: number) => {
      clearCountdown();
      setScanDisplay((prev) => ({
        ...prev,
        autoResetTotalSeconds: seconds,
        autoResetRemainingSeconds: seconds,
      }));

      countdownIntervalRef.current = window.setInterval(() => {
        setScanDisplay((prev) => {
          if (prev.autoResetRemainingSeconds <= 1) {
            clearCountdown();
            return createIdleDisplay();
          }
          return {
            ...prev,
            autoResetRemainingSeconds: prev.autoResetRemainingSeconds - 1,
          };
        });
      }, 1000);
    },
    [clearCountdown]
  );

  useEffect(() => () => clearCountdown(), [clearCountdown]);

  const showLiveToast = useCallback((message: string, isError = false) => {
    if (liveToastTimerRef.current !== null) {
      window.clearTimeout(liveToastTimerRef.current);
    }
    setLiveToast({ message, isError });
    liveToastTimerRef.current = window.setTimeout(() => setLiveToast(null), 4000);
  }, []);

  const showMembersBanner = useCallback((message: string, isError = false) => {
    if (membersBannerTimerRef.current !== null) {
      window.clearTimeout(membersBannerTimerRef.current);
    }
    setMembersBanner({ message, isError });
    membersBannerTimerRef.current = window.setTimeout(() => setMembersBanner(null), 4000);
  }, []);

  const showSettingsStatus = useCallback((message: string, isError = false) => {
    setSettingsStatus({ message, isError });
  }, []);

  const kpis = useMemo(
    () => computeDashboardKpis(db.members, db.attendanceLogs, todayIso),
    [db.members, db.attendanceLogs, todayIso]
  );

  const loadedTemplatesCount = useMemo(
    () => db.members.filter((m) => m.fingerprintTemplate.trim().length > 0).length,
    [db.members]
  );

  const clockText = useMemo(
    () =>
      now.toLocaleTimeString('ar-SY', {
        hour: '2-digit',
        minute: '2-digit',
        second: '2-digit',
        hour12: true,
      }),
    [now]
  );

  const dateText = useMemo(
    () =>
      now.toLocaleDateString('ar-SY', {
        weekday: 'long',
        year: 'numeric',
        month: '2-digit',
        day: '2-digit',
      }),
    [now]
  );

  // Reconnect simulated scanner
  const handleReconnectScanner = () => {
    if (isReconnecting) return;
    setIsReconnecting(true);
    setIsConnected(false);
    setConnectionDetail('جاري إعادة الاتصال بقارئ البصمة وتحديث الذاكرة...');

    window.setTimeout(() => {
      setIsConnected(true);
      setIsReconnecting(false);
      setConnectionDetail('قارئ البصمة الافتراضي ZKTeco Live10R جاهز للعمل');
      audioAlertService.playSuccess();
      showLiveToast('تم الاتصال بجهاز البصمة وتحديث الذاكرة بنجاح ✓');
    }, 550);
  };

  // Log allowed entry with duplicate guard & repeat same-day notice (matching LiveCheckInViewModel.cs)
  const recordAllowedEntry = useCallback(
    (member: Member, baseNote: string, secondaryOverride?: string) => {
      const scanNow = new Date();
      const scanIso = scanNow.toISOString();
      const currentTodayIso = toIsoDate(scanNow);

      const todayAllowedLogs = db.attendanceLogs
        .filter(
          (l) =>
            l.memberId === member.id &&
            l.status === AttendanceStatus.Allowed &&
            l.scanTime.slice(0, 10) === currentTodayIso
        )
        .sort((a, b) => b.scanTime.localeCompare(a.scanTime));

      const recentDuplicate = todayAllowedLogs.some(
        (l) => scanNow.getTime() - new Date(l.scanTime).getTime() < DUPLICATE_GUARD_MS
      );

      let isRepeat = false;
      let repeatNotice: string | null = null;
      let secondaryMessage =
        secondaryOverride ??
        (isExpiringSoon(member, currentTodayIso)
          ? `تنبيه: اشتراك اللاعب ينتهي خلال ${getRemainingDays(member, currentTodayIso)} يوم`
          : 'تم التحقق من صلاحية الاشتراك بنجاح — تمريناً موفقاً');

      if (recentDuplicate) {
        if (todayAllowedLogs.length >= 2) {
          isRepeat = true;
          repeatNotice = buildRepeatEntryNotice(
            todayAllowedLogs.length,
            todayAllowedLogs[0]?.scanTime
          );
        } else if (todayAllowedLogs.length === 1 && !secondaryOverride) {
          secondaryMessage = 'تم تسجيل دخولك للتو — تمريناً موفقاً';
        }
      } else {
        let finalNote = baseNote;
        if (todayAllowedLogs.length >= 1) {
          const visitNumber = todayAllowedLogs.length + 1;
          isRepeat = true;
          repeatNotice = buildRepeatEntryNotice(visitNumber, todayAllowedLogs[0]?.scanTime);
          finalNote = `${baseNote} — ${buildRepeatVisitLabel(visitNumber)}`;
        }

        setDb((prev) => ({
          ...prev,
          nextIds: { ...prev.nextIds, attendance: prev.nextIds.attendance + 1 },
          attendanceLogs: [
            {
              id: prev.nextIds.attendance,
              memberId: member.id,
              scanTime: scanIso,
              status: AttendanceStatus.Allowed,
              note: finalNote,
            },
            ...prev.attendanceLogs,
          ],
        }));
      }

      setScanDisplay({
        visualState: CheckInVisualState.Allowed,
        primaryMessage: 'يسمح للاعب بدخول التمرين - ليس عليه أي ذمة مالية',
        secondaryMessage,
        memberName: member.fullName,
        subscriptionType: member.subscriptionType,
        expiryDateDisplay: member.expiryDate,
        daysMetricLabel: 'الأيام المتبقية',
        daysMetricValue: `${getRemainingDays(member, currentTodayIso)} يوم`,
        scanTimeDisplay: scanNow.toTimeString().slice(0, 8),
        deniedMember: null,
        isRepeatEntryToday: isRepeat,
        repeatEntryNotice: repeatNotice,
        autoResetRemainingSeconds: ALLOWED_AUTO_RESET_SECONDS,
        autoResetTotalSeconds: ALLOWED_AUTO_RESET_SECONDS,
      });

      startAutoResetCountdown(ALLOWED_AUTO_RESET_SECONDS);
    },
    [db.attendanceLogs, startAutoResetCountdown]
  );

  // Simulate scanning a registered member
  const handleSimulateMemberScan = (memberId: number) => {
    const member = db.members.find((m) => m.id === memberId);
    if (!member) return;

    const scanNow = new Date();
    const currentTodayIso = toIsoDate(scanNow);

    if (isSubscriptionValid(member, currentTodayIso)) {
      audioAlertService.playSuccess();
      const matchScore = 88 + (member.id % 11);
      recordAllowedEntry(member, `دخول مسموح (مطابقة ${matchScore})`);
    } else {
      audioAlertService.playError();
      const status = !member.isActive
        ? AttendanceStatus.DeniedInactive
        : AttendanceStatus.DeniedExpired;
      const note = !member.isActive
        ? 'دخول مرفوض - الحساب مجمّد'
        : 'دخول مرفوض - الاشتراك منتهي';

      const recentDuplicate = db.attendanceLogs.some(
        (l) =>
          l.memberId === member.id &&
          l.status === status &&
          scanNow.getTime() - new Date(l.scanTime).getTime() < DUPLICATE_GUARD_MS
      );

      if (!recentDuplicate) {
        setDb((prev) => ({
          ...prev,
          nextIds: { ...prev.nextIds, attendance: prev.nextIds.attendance + 1 },
          attendanceLogs: [
            {
              id: prev.nextIds.attendance,
              memberId: member.id,
              scanTime: scanNow.toISOString(),
              status,
              note,
            },
            ...prev.attendanceLogs,
          ],
        }));
      }

      setScanDisplay({
        visualState: CheckInVisualState.Denied,
        primaryMessage: 'لا يسمح للاعب بالدخول - يترتب عليه ذمة مالية',
        secondaryMessage: member.isActive
          ? 'الاشتراك منتهي — اضغط على "تجديد الاشتراك الآن" لتجديد الاشتراك فوراً'
          : 'حساب اللاعب غير فعال / مجمّد حالياً',
        memberName: member.fullName,
        subscriptionType: member.subscriptionType,
        expiryDateDisplay: member.expiryDate,
        daysMetricLabel: 'أيام التأخير',
        daysMetricValue: `${getOverdueDays(member, currentTodayIso)} يوم`,
        scanTimeDisplay: scanNow.toTimeString().slice(0, 8),
        deniedMember: member,
        isRepeatEntryToday: false,
        repeatEntryNotice: null,
        autoResetRemainingSeconds: DENIED_AUTO_RESET_SECONDS,
        autoResetTotalSeconds: DENIED_AUTO_RESET_SECONDS,
      });

      startAutoResetCountdown(DENIED_AUTO_RESET_SECONDS);
    }
  };

  // Simulate unregistered finger scan -> opens RegisterMemberModal at step 1/3
  const handleSimulateUnregisteredScan = () => {
    resetToIdle();
    audioAlertService.playTap();
    setRegisterModalState((prev) => ({
      open: true,
      initialStep: 1,
      key: prev.key + 1,
    }));
  };

  // Save new member + initial payment
  const handleSaveNewMember = (payload: RegisterMemberPayload) => {
    const nowIso = new Date().toISOString();
    setDb((prev) => {
      const newMemberId = prev.nextIds.member;
      const newMember: Member = {
        id: newMemberId,
        fullName: payload.fullName,
        phoneNumber: payload.phoneNumber,
        fingerprintTemplate: payload.fingerprintTemplate,
        registrationDate: nowIso,
        subscriptionType: payload.subscriptionType,
        subscriptionPrice: payload.subscriptionPrice,
        startDate: payload.startDate,
        expiryDate: payload.expiryDate,
        isActive: true,
        createdAt: nowIso,
      };
      const newPayment = {
        id: prev.nextIds.payment,
        memberId: newMemberId,
        subscriptionType: payload.subscriptionType,
        amount: payload.subscriptionPrice,
        paymentDate: nowIso,
        previousExpiryDate: null,
        newExpiryDate: payload.expiryDate,
        paymentMethod: payload.paymentMethod,
        note: payload.paymentNote,
      };
      return {
        ...prev,
        nextIds: {
          ...prev.nextIds,
          member: prev.nextIds.member + 1,
          payment: prev.nextIds.payment + 1,
        },
        members: [newMember, ...prev.members],
        payments: [newPayment, ...prev.payments],
      };
    });

    setRegisterModalState((prev) => ({ ...prev, open: false }));
    const msg = `تم تسجيل اللاعب "${payload.fullName}" وتفعيل البصمة بنجاح ✓`;
    if (currentSection === AppSection.LiveCheckIn) {
      showLiveToast(msg);
    } else {
      showMembersBanner(msg);
    }
  };

  // Edit member details (does not create payment)
  const handleSaveEditedMember = (payload: EditMemberPayload) => {
    setDb((prev) => ({
      ...prev,
      members: prev.members.map((m) =>
        m.id === payload.id
          ? {
              ...m,
              fullName: payload.fullName,
              phoneNumber: payload.phoneNumber,
              subscriptionType: payload.subscriptionType,
              subscriptionPrice: payload.subscriptionPrice,
              startDate: payload.startDate,
              expiryDate: payload.expiryDate,
              isActive: payload.isActive,
            }
          : m
      ),
    }));
    setEditingMember(null);
    showMembersBanner(`تم تحديث بيانات اللاعب "${payload.fullName}" بنجاح ✓`);
  };

  // Renew subscription + record payment
  const handleConfirmRenewal = (payload: RenewSubscriptionPayload) => {
    const nowIso = new Date().toISOString();
    const targetMember = db.members.find((m) => m.id === payload.memberId);
    if (!targetMember) {
      setRenewingContext(null);
      return;
    }

    const updatedMember: Member = {
      ...targetMember,
      subscriptionType: payload.subscriptionType,
      subscriptionPrice: payload.amount,
      startDate: payload.newStartDate,
      expiryDate: payload.newExpiryDate,
      isActive: true,
    };

    setDb((prev) => ({
      ...prev,
      nextIds: { ...prev.nextIds, payment: prev.nextIds.payment + 1 },
      members: prev.members.map((m) => (m.id === payload.memberId ? updatedMember : m)),
      payments: [
        {
          id: prev.nextIds.payment,
          memberId: payload.memberId,
          subscriptionType: payload.subscriptionType,
          amount: payload.amount,
          paymentDate: nowIso,
          previousExpiryDate: targetMember.expiryDate,
          newExpiryDate: payload.newExpiryDate,
          paymentMethod: payload.paymentMethod,
          note: payload.paymentNote,
        },
        ...prev.payments,
      ],
    }));

    const wasFromReception = renewingContext?.fromReceptionDenied ?? false;
    setRenewingContext(null);

    if (wasFromReception) {
      recordAllowedEntry(
        updatedMember,
        'دخول مسموح بعد التجديد',
        'تم تجديد الاشتراك وتحصيل الدفعة بنجاح — أهلاً بك في نادي زين الشام الرياضي'
      );
      showLiveToast(
        `تم تجديد اشتراك "${updatedMember.fullName}" حتى ${updatedMember.expiryDate} ✓`
      );
    } else {
      showMembersBanner(`تم تجديد اشتراك اللاعب "${updatedMember.fullName}" بنجاح ✓`);
    }
  };

  // Re-enroll fingerprint
  const handleSaveReEnrolledFingerprint = (memberId: number, newTemplate: string) => {
    const target = db.members.find((m) => m.id === memberId);
    setDb((prev) => ({
      ...prev,
      members: prev.members.map((m) =>
        m.id === memberId ? { ...m, fingerprintTemplate: newTemplate } : m
      ),
    }));
    setReEnrollingMember(null);
    if (target) {
      showMembersBanner(
        `تم تحديث بصمة اللاعب "${target.fullName}" في قاعدة البيانات والذاكرة بنجاح ✓`
      );
    }
  };

  // Delete member with confirmation dialog
  const handleDeleteMember = (member: Member) => {
    setConfirmState({
      title: 'تأكيد حذف اللاعب',
      message: `هل أنت متأكد من حذف اللاعب "${member.fullName}" نهائياً؟\nسيتم حذف بياناته وبصمته من الجهاز وسجلاته المرتبطة.`,
      confirmLabel: 'حذف نهائي',
      danger: true,
      onConfirm: () => {
        setDb((prev) => ({
          ...prev,
          members: prev.members.filter((m) => m.id !== member.id),
          payments: prev.payments.filter((p) => p.memberId !== member.id),
          attendanceLogs: prev.attendanceLogs.filter((l) => l.memberId !== member.id),
        }));
        setConfirmState(null);
        showMembersBanner(`تم حذف اللاعب "${member.fullName}" وإزالة بصمته من الذاكرة ✓`);
      },
    });
  };

  // Subscription plans CRUD
  const handleCreatePlan = (plan: Omit<SubscriptionPlan, 'id'>) => {
    setDb((prev) => ({
      ...prev,
      nextIds: { ...prev.nextIds, plan: prev.nextIds.plan + 1 },
      plans: [...prev.plans, { ...plan, id: prev.nextIds.plan }],
    }));
    showSettingsStatus(`تمت إضافة الباقة "${plan.name}" بنجاح ✓`);
  };

  const handleUpdatePlan = (plan: SubscriptionPlan) => {
    setDb((prev) => ({
      ...prev,
      plans: prev.plans.map((p) => (p.id === plan.id ? plan : p)),
    }));
    showSettingsStatus(`تم تحديث الباقة "${plan.name}" بنجاح ✓`);
  };

  const handleTogglePlanActive = (plan: SubscriptionPlan) => {
    const nextActive = !plan.isActive;
    setDb((prev) => ({
      ...prev,
      plans: prev.plans.map((p) => (p.id === plan.id ? { ...p, isActive: nextActive } : p)),
    }));
    showSettingsStatus(
      nextActive ? `تم تفعيل الباقة "${plan.name}" ✓` : `تم تعطيل الباقة "${plan.name}"`
    );
  };

  const handleDeletePlan = (plan: SubscriptionPlan) => {
    setConfirmState({
      title: 'تأكيد حذف الباقة',
      message: `هل تريد حذف باقة "${plan.name}"؟`,
      confirmLabel: 'حذف الباقة',
      danger: true,
      onConfirm: () => {
        setDb((prev) => ({
          ...prev,
          plans: prev.plans.filter((p) => p.id !== plan.id),
        }));
        setConfirmState(null);
        showSettingsStatus(`تم حذف الباقة "${plan.name}" ✓`);
      },
    });
  };

  // Backups & Restore
  const handleCreateManualBackup = () => {
    const snap = createBackupSnapshot(db);
    setBackups((prev) => [snap, ...prev].slice(0, 30));
    showSettingsStatus(`تم إنشاء نسخة احتياطية بنجاح: ${snap.fileName} ✓`);
  };

  const handleExportBackupFile = () => {
    const snap = createBackupSnapshot(db, 'ZainAlShamGym_Export');
    setBackups((prev) => [snap, ...prev].slice(0, 30));
    const blob = new Blob([snap.payloadJson], { type: 'application/json;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = snap.fileName;
    document.body.appendChild(a);
    a.click();
    a.remove();
    URL.revokeObjectURL(url);
    showSettingsStatus(`تم تصدير النسخة الاحتياطية: ${snap.fileName} ✓`);
  };

  const executeRestore = (displayName: string, jsonText: string) => {
    setConfirmState({
      title: 'تأكيد استعادة النسخة الاحتياطية',
      message: `هل أنت متأكد من استعادة النسخة الاحتياطية:\n${displayName}\n\nسيتم استبدال قاعدة البيانات الحالية (مع أخذ نسخة وقائية تلقائية قبل الاستعادة) وإعادة تحميل جميع بصمات اللاعبين.`,
      confirmLabel: 'نعم، استعادة الآن',
      danger: true,
      onConfirm: () => {
        try {
          const restored = parseBackupPayload(jsonText);
          const safetySnap = createBackupSnapshot(db, 'ZainAlShamGym_PreRestore');
          setBackups((prev) => [safetySnap, ...prev].slice(0, 30));
          setDb(restored);
          setConfirmState(null);
          resetToIdle();
          const count = restored.members.filter(
            (m) => m.fingerprintTemplate.trim().length > 0
          ).length;
          showSettingsStatus(
            `تمت استعادة النسخة بنجاح وإعادة تحميل ${count} بصمة في الذاكرة ✓`
          );
        } catch (err) {
          setConfirmState(null);
          showSettingsStatus(
            `فشلت عملية الاستعادة: ${err instanceof Error ? err.message : 'ملف غير صالح'}`,
            true
          );
        }
      },
    });
  };

  const navItems: { id: AppSection; label: string; icon: React.ReactNode }[] = [
    {
      id: AppSection.LiveCheckIn,
      label: 'شاشة الاستقبال والبصمة',
      icon: <CheckCircle2 className="w-[18px] h-[18px] shrink-0" />,
    },
    {
      id: AppSection.Members,
      label: 'إدارة اللاعبين',
      icon: <Users className="w-[18px] h-[18px] shrink-0" />,
    },
    {
      id: AppSection.Reports,
      label: 'السجل المالي وسجل الدخول',
      icon: <BarChart3 className="w-[18px] h-[18px] shrink-0" />,
    },
    {
      id: AppSection.Settings,
      label: 'الإعدادات والنسخ الاحتياطي',
      icon: <Settings className="w-[18px] h-[18px] shrink-0" />,
    },
  ];

  const handleSelectSection = (section: AppSection) => {
    setCurrentSection(section);
    setMobileMenuOpen(false);
  };

  const sidebarContent = (
    <div className="flex flex-col justify-between h-full">
      <div>
        {/* BRANDING */}
        <div className="text-center mb-7">
          <DumbbellBrandLogo />
          <h1 className="mt-3 text-[20px] font-bold text-[#F59E0B] leading-snug">
            نادي زين الشام الرياضي
          </h1>
          <p className="mt-1 text-[11px] font-semibold text-[#94A3B8]">
            بإدارة الكابتن: فادي نصرالله و محمد جمال زمزوم
          </p>
        </div>

        {/* NAVIGATION MENU */}
        <nav aria-label="القائمة الرئيسية">
          <p className="text-xs font-bold text-[#64748B] px-2 mb-2.5">القائمة الرئيسية</p>
          <div className="flex flex-col gap-1.5">
            {navItems.map((item) => {
              const active = currentSection === item.id;
              return (
                <button
                  key={item.id}
                  type="button"
                  aria-current={active ? 'page' : undefined}
                  onClick={() => handleSelectSection(item.id)}
                  className={`w-full flex items-center gap-2.5 rounded-[11px] px-4 py-3 text-[15px] border-r-4 text-right transition cursor-pointer ${
                    active
                      ? 'bg-[#1E293B] border-[#F59E0B] text-[#F59E0B] font-bold'
                      : 'bg-transparent border-transparent text-[#94A3B8] font-semibold hover:bg-[#162033] hover:text-[#F8FAFC]'
                  }`}
                >
                  {item.icon}
                  <span>{item.label}</span>
                </button>
              );
            })}
          </div>
        </nav>
      </div>

      {/* LIVE CLOCK FOOTER */}
      <div className="mt-4 rounded-xl border border-[#334155] bg-[#111A2E] px-3.5 py-3 text-center">
        <p className="text-lg font-bold text-[#F8FAFC] tabular-nums">{clockText}</p>
        <p className="mt-1 text-xs text-[#94A3B8]">{dateText}</p>
      </div>
    </div>
  );

  return (
    <div className="min-h-screen bg-[#0F172A] text-[#F8FAFC] flex flex-col lg:flex-row">
      {/* MOBILE HEADER */}
      <div className="lg:hidden flex items-center justify-between bg-[#0B1220] border-b border-[#334155] px-4 py-3">
        <div className="flex items-center gap-2.5">
          <button
            type="button"
            onClick={() => setMobileMenuOpen(true)}
            aria-label="فتح القائمة"
            className="rounded-lg border border-[#334155] bg-[#1E293B] p-2 text-[#F8FAFC]"
          >
            <Menu className="w-5 h-5" />
          </button>
          <span className="font-bold text-[#F59E0B] text-base">نادي زين الشام الرياضي</span>
        </div>
        <span className="text-xs text-[#94A3B8] tabular-nums">{clockText}</span>
      </div>

      {/* MOBILE DRAWER */}
      {mobileMenuOpen && (
        <div className="fixed inset-0 z-50 lg:hidden flex">
          <div className="w-[270px] max-w-[85vw] bg-[#0B1220] border-l border-[#334155] p-5 relative h-full">
            <button
              type="button"
              onClick={() => setMobileMenuOpen(false)}
              aria-label="إغلاق القائمة"
              className="absolute left-3 top-3 rounded-lg p-1.5 text-[#94A3B8] hover:text-white"
            >
              <X className="w-5 h-5" />
            </button>
            {sidebarContent}
          </div>
          <button
            type="button"
            aria-label="إغلاق الخلفية"
            className="flex-1 bg-black/60"
            onClick={() => setMobileMenuOpen(false)}
          />
        </div>
      )}

      {/* DESKTOP RIGHT-TO-LEFT SIDEBAR */}
      <aside className="hidden lg:block w-[270px] shrink-0 bg-[#0B1220] border-l border-[#334155] px-[18px] py-[22px] sticky top-0 h-screen">
        {sidebarContent}
      </aside>

      {/* MAIN WORKSPACE COLUMN */}
      <main className="flex-1 flex flex-col p-4 lg:px-5 lg:py-4 gap-3.5 min-w-0">
        {/* TOP HEADER BAR */}
        <header className="rounded-[14px] border border-[#334155] bg-[#1E293B] px-4.5 py-3 flex flex-wrap items-center justify-between gap-3">
          {/* Status Badge & Details */}
          <div className="flex flex-wrap items-center gap-3">
            <div
              className={`inline-flex items-center gap-2 rounded-[10px] border px-3 py-1.5 ${
                isConnected
                  ? 'bg-[#132A20] border-[#22C55E]'
                  : 'bg-[#2D161A] border-[#EF4444]'
              }`}
              title={connectionDetail}
            >
              <span
                className={`w-2.5 h-2.5 rounded-full ${
                  isConnected ? 'bg-[#22C55E]' : 'bg-[#EF4444]'
                }`}
              />
              <span className="text-[13.5px] font-bold text-[#F8FAFC]">
                {isReconnecting ? 'جاري الاتصال...' : isConnected ? 'متصل' : 'غير متصل'}
              </span>
            </div>

            <span className="text-[13px] text-[#94A3B8] hidden sm:inline">
              {connectionDetail}
            </span>

            <div className="rounded-lg border border-[#334155] bg-[#0F172A] px-2.5 py-1 text-xs font-semibold text-[#F59E0B]">
              البصمات المحمّلة: {loadedTemplatesCount}
            </div>
          </div>

          {/* Left Header Controls (End in RTL) */}
          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={handleReconnectScanner}
              disabled={isReconnecting}
              className="rounded-[10px] border border-[#334155] bg-[#273549] px-3.5 py-2 text-[13px] font-semibold text-[#F8FAFC] hover:bg-[#334155] disabled:opacity-50 cursor-pointer flex items-center gap-1.5"
            >
              <RefreshCw className={`w-3.5 h-3.5 ${isReconnecting ? 'animate-spin' : ''}`} />
              إعادة الاتصال
            </button>

            <button
              type="button"
              onClick={() => setIsMuted((prev) => !prev)}
              className="rounded-[10px] border border-[#334155] bg-[#273549] px-3.5 py-2 text-[13px] font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer flex items-center gap-1.5"
            >
              {isMuted ? <VolumeX className="w-4 h-4 text-[#FCA5A5]" /> : <Volume2 className="w-4 h-4 text-[#4ADE80]" />}
              {isMuted ? 'تشغيل الصوت' : 'كتم الصوت'}
            </button>
          </div>
        </header>

        {/* ACTIVE SECTION CONTENT */}
        <div className="flex-1 min-h-0">
          {currentSection === AppSection.LiveCheckIn && (
            <LiveCheckInView
              kpis={kpis}
              scanDisplay={scanDisplay}
              members={db.members}
              todayIso={todayIso}
              isConnected={isConnected}
              toast={liveToast}
              onSimulateMemberScan={handleSimulateMemberScan}
              onSimulateUnregisteredScan={handleSimulateUnregisteredScan}
              onRenewDeniedMember={(member) => {
                clearCountdown();
                setRenewingContext({ member, fromReceptionDenied: true });
              }}
              onResetToIdle={resetToIdle}
            />
          )}

          {currentSection === AppSection.Members && (
            <MembersDirectoryView
              members={db.members}
              todayIso={todayIso}
              banner={membersBanner}
              onRegisterNewMember={() =>
                setRegisterModalState((prev) => ({
                  open: true,
                  initialStep: 0,
                  key: prev.key + 1,
                }))
              }
              onEditMember={(member) => setEditingMember(member)}
              onRenewMember={(member) =>
                setRenewingContext({ member, fromReceptionDenied: false })
              }
              onReEnrollFingerprint={(member) => setReEnrollingMember(member)}
              onDeleteMember={handleDeleteMember}
              onRefresh={() => showMembersBanner('تم تحديث قائمة اللاعبين ✓')}
            />
          )}

          {currentSection === AppSection.Reports && (
            <ReportsLogsView
              members={db.members}
              attendanceLogs={db.attendanceLogs}
              payments={db.payments}
              todayIso={todayIso}
            />
          )}

          {currentSection === AppSection.Settings && (
            <SettingsBackupView
              plans={db.plans}
              backups={backups}
              isMuted={isMuted}
              statusBanner={settingsStatus}
              onToggleMute={setIsMuted}
              onTestSuccessAudio={() => audioAlertService.playSuccess()}
              onTestErrorAudio={() => audioAlertService.playError()}
              onCreatePlan={handleCreatePlan}
              onUpdatePlan={handleUpdatePlan}
              onTogglePlanActive={handleTogglePlanActive}
              onDeletePlan={handleDeletePlan}
              onCreateManualBackup={handleCreateManualBackup}
              onExportBackupFile={handleExportBackupFile}
              onRestoreFromSnapshot={(snap) => executeRestore(snap.fileName, snap.payloadJson)}
              onRestoreFromExternalJson={(fileName, jsonText) =>
                executeRestore(fileName, jsonText)
              }
              onShowStatus={showSettingsStatus}
            />
          )}
        </div>
      </main>

      {/* MODALS */}
      {registerModalState.open && (
        <RegisterMemberModal
          key={registerModalState.key}
          open={registerModalState.open}
          initialStep={registerModalState.initialStep}
          plans={db.plans}
          todayIso={todayIso}
          onSave={handleSaveNewMember}
          onClose={() => setRegisterModalState((prev) => ({ ...prev, open: false }))}
        />
      )}

      {editingMember && (
        <EditMemberModal
          key={editingMember.id}
          member={editingMember}
          plans={db.plans}
          todayIso={todayIso}
          onSave={handleSaveEditedMember}
          onClose={() => setEditingMember(null)}
        />
      )}

      {renewingContext && (
        <RenewSubscriptionModal
          key={renewingContext.member.id}
          member={renewingContext.member}
          plans={db.plans}
          todayIso={todayIso}
          onConfirm={handleConfirmRenewal}
          onClose={() => {
            const wasFromReception = renewingContext.fromReceptionDenied;
            setRenewingContext(null);
            if (wasFromReception) {
              startAutoResetCountdown(DENIED_AUTO_RESET_SECONDS);
            }
          }}
        />
      )}

      {reEnrollingMember && (
        <ReEnrollFingerprintModal
          key={reEnrollingMember.id}
          member={reEnrollingMember}
          onSave={handleSaveReEnrolledFingerprint}
          onClose={() => setReEnrollingMember(null)}
        />
      )}

      <ConfirmDialog
        open={confirmState !== null}
        title={confirmState?.title ?? ''}
        message={confirmState?.message ?? ''}
        confirmLabel={confirmState?.confirmLabel}
        danger={confirmState?.danger}
        onConfirm={() => confirmState?.onConfirm()}
        onCancel={() => setConfirmState(null)}
      />
    </div>
  );
}

export default App;
