import React, { useRef, useState } from 'react';
import { BackupSnapshot, SubscriptionPlan } from '../domain/types';
import {
  formatBytes,
  formatDateTime,
  formatNumber,
  normalizeDigits,
} from '../domain/gymLogic';

interface SettingsBackupViewProps {
  plans: SubscriptionPlan[];
  backups: BackupSnapshot[];
  isMuted: boolean;
  statusBanner: { message: string; isError: boolean } | null;
  onToggleMute: (muted: boolean) => void;
  onTestSuccessAudio: () => void;
  onTestErrorAudio: () => void;
  onCreatePlan: (plan: Omit<SubscriptionPlan, 'id'>) => void;
  onUpdatePlan: (plan: SubscriptionPlan) => void;
  onTogglePlanActive: (plan: SubscriptionPlan) => void;
  onDeletePlan: (plan: SubscriptionPlan) => void;
  onCreateManualBackup: () => void;
  onExportBackupFile: () => void;
  onRestoreFromSnapshot: (snapshot: BackupSnapshot) => void;
  onRestoreFromExternalJson: (fileName: string, jsonText: string) => void;
  onShowStatus: (message: string, isError?: boolean) => void;
}

export const SettingsBackupView: React.FC<SettingsBackupViewProps> = ({
  plans,
  backups,
  isMuted,
  statusBanner,
  onToggleMute,
  onTestSuccessAudio,
  onTestErrorAudio,
  onCreatePlan,
  onUpdatePlan,
  onTogglePlanActive,
  onDeletePlan,
  onCreateManualBackup,
  onExportBackupFile,
  onRestoreFromSnapshot,
  onRestoreFromExternalJson,
  onShowStatus,
}) => {
  const [editingPlanId, setEditingPlanId] = useState<number | null>(null);
  const [planName, setPlanName] = useState('');
  const [planDurationDays, setPlanDurationDays] = useState('30');
  const [planDefaultPrice, setPlanDefaultPrice] = useState('150');
  const [planIsActive, setPlanIsActive] = useState(true);
  const fileInputRef = useRef<HTMLInputElement | null>(null);

  const isEditing = editingPlanId !== null;

  const clearForm = () => {
    setEditingPlanId(null);
    setPlanName('');
    setPlanDurationDays('30');
    setPlanDefaultPrice('150');
    setPlanIsActive(true);
  };

  const handleEditClick = (plan: SubscriptionPlan) => {
    setEditingPlanId(plan.id);
    setPlanName(plan.name);
    setPlanDurationDays(String(plan.durationDays));
    setPlanDefaultPrice(String(plan.defaultPrice));
    setPlanIsActive(plan.isActive);
  };

  const handleSavePlan = (e: React.FormEvent) => {
    e.preventDefault();
    const trimmed = planName.trim();
    if (trimmed.length < 2) {
      onShowStatus('يرجى إدخال اسم باقة صحيح.', true);
      return;
    }

    const days = Number.parseInt(normalizeDigits(planDurationDays).trim(), 10);
    if (!Number.isInteger(days) || days < 1 || days > 3650) {
      onShowStatus('يرجى إدخال عدد أيام صحيح (من 1 إلى 3650).', true);
      return;
    }

    const price = Number.parseFloat(normalizeDigits(planDefaultPrice).trim());
    if (!Number.isFinite(price) || price < 0) {
      onShowStatus('يرجى إدخال سعر صحيح للباقة.', true);
      return;
    }

    if (editingPlanId !== null) {
      onUpdatePlan({
        id: editingPlanId,
        name: trimmed,
        durationDays: days,
        defaultPrice: price,
        isActive: planIsActive,
      });
    } else {
      onCreatePlan({
        name: trimmed,
        durationDays: days,
        defaultPrice: price,
        isActive: planIsActive,
      });
    }
    clearForm();
  };

  const handleExternalFileChange = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    try {
      const text = await file.text();
      onRestoreFromExternalJson(file.name, text);
    } catch {
      onShowStatus('تعذر قراءة ملف النسخة الاحتياطية.', true);
    }
  };

  return (
    <div className="flex flex-col gap-3.5 h-full">
      <div className="grid grid-cols-1 xl:grid-cols-12 gap-4 flex-1">
        {/* RIGHT COLUMN (FIRST IN RTL): SUBSCRIPTION PLANS MANAGEMENT */}
        <div className="xl:col-span-7 rounded-[14px] border border-[#334155] bg-[#1E293B] p-5 flex flex-col gap-4">
          <h2 className="text-[19px] font-bold text-[#F59E0B]">
            إدارة باقات الاشتراك والأسعار
          </h2>

          {/* Plan Add/Edit Form */}
          <form
            onSubmit={handleSavePlan}
            className="rounded-xl border border-[#334155] bg-[#0F172A] p-4 flex flex-col gap-3"
          >
            <h3 className="text-sm font-bold text-[#F8FAFC]">
              {isEditing ? 'تعديل باقة الاشتراك' : 'إضافة باقة اشتراك جديدة'}
            </h3>

            <div className="grid grid-cols-1 sm:grid-cols-4 gap-2.5">
              <div className="sm:col-span-2">
                <label
                  htmlFor="plan-name-input"
                  className="block text-xs text-[#94A3B8] mb-1"
                >
                  اسم الباقة
                </label>
                <input
                  id="plan-name-input"
                  type="text"
                  value={planName}
                  onChange={(e) => setPlanName(e.target.value)}
                  placeholder="مثال: نصف شهري (15 يوم)"
                  className="w-full h-9.5 rounded-[9px] border border-[#334155] bg-[#1E293B] px-3 text-sm text-[#F8FAFC] placeholder-[#64748B] focus:border-[#F59E0B] focus:outline-none"
                />
              </div>

              <div>
                <label
                  htmlFor="plan-days-input"
                  className="block text-xs text-[#94A3B8] mb-1"
                >
                  المدة (أيام)
                </label>
                <input
                  id="plan-days-input"
                  type="text"
                  dir="ltr"
                  value={planDurationDays}
                  onChange={(e) => setPlanDurationDays(e.target.value)}
                  className="w-full h-9.5 rounded-[9px] border border-[#334155] bg-[#1E293B] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none"
                />
              </div>

              <div>
                <label
                  htmlFor="plan-price-input"
                  className="block text-xs text-[#94A3B8] mb-1"
                >
                  السعر الافتراضي
                </label>
                <input
                  id="plan-price-input"
                  type="text"
                  dir="ltr"
                  value={planDefaultPrice}
                  onChange={(e) => setPlanDefaultPrice(e.target.value)}
                  className="w-full h-9.5 rounded-[9px] border border-[#334155] bg-[#1E293B] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none"
                />
              </div>
            </div>

            <div className="flex flex-wrap items-center justify-between gap-3 pt-1">
              <label className="inline-flex items-center gap-2 text-sm text-[#F8FAFC] cursor-pointer">
                <input
                  type="checkbox"
                  checked={planIsActive}
                  onChange={(e) => setPlanIsActive(e.target.checked)}
                  className="w-4 h-4 accent-[#F59E0B]"
                />
                <span>الباقة مفعلة وتظهر في شاشة التسجيل</span>
              </label>

              <div className="flex items-center gap-2">
                <button
                  type="submit"
                  className="rounded-[10px] bg-[#16A34A] px-4 py-2 text-sm font-bold text-white hover:bg-[#15803D] cursor-pointer"
                >
                  {isEditing ? 'حفظ التعديلات' : 'إضافة الباقة'}
                </button>
                {isEditing && (
                  <button
                    type="button"
                    onClick={clearForm}
                    className="rounded-[10px] border border-[#334155] bg-[#273549] px-3.5 py-2 text-sm font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer"
                  >
                    جديد
                  </button>
                )}
              </div>
            </div>
          </form>

          {/* Plans DataGrid */}
          <div className="overflow-x-auto flex-1 rounded-xl border border-[#334155]">
            <table className="w-full text-right border-collapse min-w-[540px]">
              <thead>
                <tr className="bg-[#0F172A] border-b border-[#334155] text-[#F59E0B] text-[13px] font-bold">
                  <th className="py-2.5 px-3">اسم الباقة</th>
                  <th className="py-2.5 px-3">الأيام</th>
                  <th className="py-2.5 px-3">السعر</th>
                  <th className="py-2.5 px-3">الحالة</th>
                  <th className="py-2.5 px-3">إجراءات</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#293548] text-[13.5px]">
                {plans.map((plan, idx) => (
                  <tr
                    key={plan.id}
                    className={`${
                      idx % 2 === 1 ? 'bg-[#182234]' : 'bg-[#1E293B]'
                    } hover:bg-[#26354C]`}
                  >
                    <td className="py-2.5 px-3 font-bold text-[#F8FAFC]">{plan.name}</td>
                    <td className="py-2.5 px-3 text-[#E2E8F0]">{plan.durationDays}</td>
                    <td className="py-2.5 px-3 text-[#E2E8F0]">
                      {formatNumber(plan.defaultPrice)}
                    </td>
                    <td className="py-2.5 px-3">
                      <span
                        className={`font-bold text-xs ${
                          plan.isActive ? 'text-[#4ADE80]' : 'text-[#F87171]'
                        }`}
                      >
                        {plan.isActive ? 'مفعلة' : 'معطلة'}
                      </span>
                    </td>
                    <td className="py-2.5 px-3">
                      <div className="flex items-center gap-1.5">
                        <button
                          type="button"
                          onClick={() => handleEditClick(plan)}
                          aria-label={`تعديل باقة ${plan.name}`}
                          className="rounded-lg border border-[#334155] bg-[#273549] px-2.5 py-1 text-xs font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer"
                        >
                          تعديل
                        </button>
                        <button
                          type="button"
                          onClick={() => onTogglePlanActive(plan)}
                          aria-label={`تبديل حالة باقة ${plan.name}`}
                          className="rounded-lg bg-[#F59E0B] px-2.5 py-1 text-xs font-bold text-[#0F172A] hover:bg-[#D97706] cursor-pointer"
                        >
                          تبديل
                        </button>
                        <button
                          type="button"
                          onClick={() => onDeletePlan(plan)}
                          aria-label={`حذف باقة ${plan.name}`}
                          className="rounded-lg bg-[#DC2626] px-2.5 py-1 text-xs font-bold text-white hover:bg-[#B91C1C] cursor-pointer"
                        >
                          حذف
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>

        {/* LEFT COLUMN (SECOND IN RTL): AUDIO + BACKUP & RESTORE */}
        <div className="xl:col-span-5 flex flex-col gap-4">
          {/* Audio Settings Card */}
          <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] p-5">
            <h2 className="text-[18px] font-bold text-[#F59E0B] mb-3">
              إعدادات الصوت والتنبيهات
            </h2>

            <label className="inline-flex items-center gap-2.5 text-sm text-[#F8FAFC] cursor-pointer mb-3.5">
              <input
                type="checkbox"
                checked={isMuted}
                onChange={(e) => onToggleMute(e.target.checked)}
                className="w-4 h-4 accent-[#F59E0B]"
              />
              <span>كتم أصوات التنبيه (الصوت الهادئ)</span>
            </label>

            <div className="flex flex-wrap items-center gap-2.5">
              <button
                type="button"
                onClick={onTestSuccessAudio}
                className="rounded-[10px] bg-[#16A34A] px-3.5 py-2 text-[13px] font-bold text-white hover:bg-[#15803D] cursor-pointer"
              >
                اختبار صوت القبول
              </button>
              <button
                type="button"
                onClick={onTestErrorAudio}
                className="rounded-[10px] bg-[#DC2626] px-3.5 py-2 text-[13px] font-bold text-white hover:bg-[#B91C1C] cursor-pointer"
              >
                اختبار صوت الرفض
              </button>
            </div>
          </div>

          {/* Backup & Restore Card */}
          <div className="flex-1 rounded-[14px] border border-[#334155] bg-[#1E293B] p-5 flex flex-col gap-3">
            <div>
              <h2 className="text-[18px] font-bold text-[#F59E0B]">
                النسخ الاحتياطي والاستعادة
              </h2>
              <p className="mt-1 text-xs text-[#64748B]">
                تخزين النسخ الاحتياطية محلياً في المتصفح (آخر 30 نسخة) مع إمكانية التصدير والاستعادة كملف JSON
              </p>
            </div>

            <div className="flex flex-wrap items-center gap-2">
              <button
                type="button"
                onClick={onCreateManualBackup}
                className="rounded-[10px] bg-[#F59E0B] px-4 py-2 text-sm font-bold text-[#0F172A] hover:bg-[#D97706] cursor-pointer"
              >
                نسخ احتياطي الآن
              </button>
              <button
                type="button"
                onClick={onExportBackupFile}
                className="rounded-[10px] border border-[#334155] bg-[#273549] px-3.5 py-2 text-sm font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer"
              >
                تصدير نسخة...
              </button>
              <button
                type="button"
                onClick={() => fileInputRef.current?.click()}
                className="rounded-[10px] border border-[#334155] bg-[#273549] px-3.5 py-2 text-sm font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer"
              >
                استعادة من ملف...
              </button>
              <input
                ref={fileInputRef}
                type="file"
                accept=".json,application/json"
                onChange={handleExternalFileChange}
                className="hidden"
              />
            </div>

            <div className="overflow-x-auto flex-1 rounded-xl border border-[#334155]">
              <table className="w-full text-right border-collapse min-w-[400px]">
                <thead>
                  <tr className="bg-[#0F172A] border-b border-[#334155] text-[#F59E0B] text-xs font-bold">
                    <th className="py-2.5 px-2.5">اسم النسخة</th>
                    <th className="py-2.5 px-2.5">التاريخ</th>
                    <th className="py-2.5 px-2.5">الحجم</th>
                    <th className="py-2.5 px-2.5">استعادة</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#293548] text-xs">
                  {backups.length === 0 ? (
                    <tr>
                      <td colSpan={4} className="py-8 text-center text-[#94A3B8]">
                        لا توجد نسخ احتياطية محفوظة بعد — اضغط &quot;نسخ احتياطي الآن&quot;
                      </td>
                    </tr>
                  ) : (
                    backups.map((bk, idx) => (
                      <tr
                        key={bk.id}
                        className={`${
                          idx % 2 === 1 ? 'bg-[#182234]' : 'bg-[#1E293B]'
                        } hover:bg-[#26354C]`}
                      >
                        <td className="py-2.5 px-2.5 font-semibold text-[#F8FAFC] break-all">
                          {bk.fileName}
                        </td>
                        <td className="py-2.5 px-2.5 text-[#CBD5E1]" dir="ltr">
                          {formatDateTime(bk.createdAt, false)}
                        </td>
                        <td className="py-2.5 px-2.5 text-[#94A3B8]" dir="ltr">
                          {formatBytes(bk.sizeBytes)}
                        </td>
                        <td className="py-2.5 px-2.5">
                          <button
                            type="button"
                            onClick={() => onRestoreFromSnapshot(bk)}
                            className="rounded-lg bg-[#DC2626] px-2.5 py-1 text-xs font-bold text-white hover:bg-[#B91C1C] cursor-pointer"
                          >
                            استعادة النسخة
                          </button>
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      </div>

      {/* STATUS FEEDBACK BANNER + SUBTLE DESIGNER FOOTER */}
      <div className="flex flex-col gap-1.5">
        {statusBanner && (
          <div
            role="status"
            className={`rounded-[10px] border px-4 py-2.5 text-sm font-bold text-white ${
              statusBanner.isError
                ? 'bg-[#7F1D1D] border-[#EF4444]'
                : 'bg-[#14532D] border-[#22C55E]'
            }`}
          >
            {statusBanner.message}
          </div>
        )}
        <p className="text-[11.5px] text-[#64748B]/75 text-right px-1">
          مصمم التطبيق : م.عبدالرحمن عدنان كبيسي
        </p>
      </div>
    </div>
  );
};
