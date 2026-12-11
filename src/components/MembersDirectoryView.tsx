import React, { useMemo, useState } from 'react';
import { RefreshCw, Search, UserPlus } from 'lucide-react';
import { Member, MemberFilterStatus } from '../domain/types';
import {
  filterMembers,
  formatNumber,
  getMemberDaysSummary,
  getMemberStatusArabic,
  isExpiringSoon,
  isSubscriptionValid,
} from '../domain/gymLogic';

interface MembersDirectoryViewProps {
  members: Member[];
  todayIso: string;
  banner: { message: string; isError: boolean } | null;
  onRegisterNewMember: () => void;
  onEditMember: (member: Member) => void;
  onRenewMember: (member: Member) => void;
  onReEnrollFingerprint: (member: Member) => void;
  onDeleteMember: (member: Member) => void;
  onRefresh: () => void;
}

const FILTER_OPTIONS: { value: MemberFilterStatus; label: string }[] = [
  { value: MemberFilterStatus.All, label: 'الكل' },
  { value: MemberFilterStatus.Active, label: 'فعال' },
  { value: MemberFilterStatus.Expired, label: 'منتهي' },
  { value: MemberFilterStatus.ExpiringSoon, label: 'ينتهي خلال 3 أيام' },
];

export const MembersDirectoryView: React.FC<MembersDirectoryViewProps> = ({
  members,
  todayIso,
  banner,
  onRegisterNewMember,
  onEditMember,
  onRenewMember,
  onReEnrollFingerprint,
  onDeleteMember,
  onRefresh,
}) => {
  const [searchTerm, setSearchTerm] = useState('');
  const [selectedFilter, setSelectedFilter] = useState<MemberFilterStatus>(
    MemberFilterStatus.All
  );

  const filteredMembers = useMemo(
    () => filterMembers(members, searchTerm, selectedFilter, todayIso),
    [members, searchTerm, selectedFilter, todayIso]
  );

  return (
    <div className="flex flex-col gap-3.5 h-full relative">
      {/* SEARCH & FILTER TOOLBAR */}
      <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] p-4.5 flex flex-col gap-3.5">
        <div className="flex flex-col md:flex-row md:items-center justify-between gap-3">
          <div>
            <h2 className="text-xl font-bold text-[#F59E0B]">إدارة اللاعبين</h2>
            <p className="text-xs text-[#94A3B8] mt-0.5">
              عدد النتائج: {filteredMembers.length} لاعب
            </p>
          </div>

          <div className="relative flex-1 max-w-md">
            <Search className="w-4 h-4 text-[#64748B] absolute right-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
            <input
              type="text"
              value={searchTerm}
              onChange={(e) => setSearchTerm(e.target.value)}
              placeholder="ابحث بالاسم الكامل أو رقم الجوال..."
              aria-label="ابحث بالاسم الكامل أو رقم الجوال"
              className="w-full h-[42px] rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] pr-10 pl-3.5 text-sm text-[#F8FAFC] placeholder-[#64748B] focus:border-[#F59E0B] focus:outline-none"
            />
          </div>

          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={onRegisterNewMember}
              className="h-[40px] rounded-[10px] bg-[#F59E0B] px-4 text-sm font-bold text-[#0F172A] transition hover:bg-[#D97706] cursor-pointer flex items-center gap-1.5"
            >
              <UserPlus className="w-4 h-4" />
              تسجيل لاعب جديد
            </button>
            <button
              type="button"
              onClick={onRefresh}
              className="h-[40px] rounded-[10px] border border-[#334155] bg-[#273549] px-3.5 text-sm font-semibold text-[#F8FAFC] transition hover:bg-[#334155] cursor-pointer flex items-center gap-1.5"
            >
              <RefreshCw className="w-3.5 h-3.5" />
              تحديث القائمة
            </button>
          </div>
        </div>

        {/* Status Filter Pills */}
        <div className="flex flex-wrap items-center gap-2">
          <span className="text-[13.5px] text-[#94A3B8] ml-1">تصفية الحالة:</span>
          {FILTER_OPTIONS.map((opt) => {
            const active = selectedFilter === opt.value;
            return (
              <button
                key={opt.value}
                type="button"
                aria-pressed={active}
                onClick={() => setSelectedFilter(opt.value)}
                className={`rounded-full border px-4 py-1.5 text-[13px] transition cursor-pointer ${
                  active
                    ? 'border-[#F59E0B] bg-[#F59E0B] text-[#0F172A] font-bold'
                    : 'border-[#334155] bg-[#0F172A] text-[#94A3B8] font-semibold hover:border-[#F59E0B] hover:text-[#F8FAFC]'
                }`}
              >
                {opt.label}
              </button>
            );
          })}
        </div>
      </div>

      {/* MEMBERS DATAGRID */}
      <div className="flex-1 rounded-[14px] border border-[#334155] bg-[#1E293B] overflow-hidden flex flex-col">
        <div className="overflow-x-auto flex-1">
          <table className="w-full text-right border-collapse min-w-[920px]">
            <thead>
              <tr className="bg-[#0F172A] border-b border-[#334155] text-[#F59E0B] text-[12.5px] font-bold whitespace-nowrap">
                <th className="py-3 px-2 w-8">#</th>
                <th className="py-3 px-2">الاسم الكامل</th>
                <th className="py-3 px-2">رقم الجوال</th>
                <th className="py-3 px-2">نوع الاشتراك</th>
                <th className="py-3 px-2">السعر</th>
                <th className="py-3 px-2">تاريخ البدء</th>
                <th className="py-3 px-2">تاريخ الانتهاء</th>
                <th className="py-3 px-2">الأيام المتبقية</th>
                <th className="py-3 px-2">الحالة</th>
                <th className="py-3 px-2">الإجراءات</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[#293548] text-[13px]">
              {filteredMembers.length === 0 ? (
                <tr>
                  <td colSpan={10} className="py-12 text-center text-[#94A3B8]">
                    لا يوجد لاعبون مطابقون لمعايير البحث أو التصفية الحالية.
                  </td>
                </tr>
              ) : (
                filteredMembers.map((member, index) => {
                  const valid = isSubscriptionValid(member, todayIso);
                  const soon = isExpiringSoon(member, todayIso);
                  const badgeBg = !valid
                    ? 'bg-[#7F1D1D]'
                    : soon
                      ? 'bg-[#78350F]'
                      : 'bg-[#14532D]';

                  return (
                    <tr
                      key={member.id}
                      className={`${
                        index % 2 === 1 ? 'bg-[#182234]' : 'bg-[#1E293B]'
                      } hover:bg-[#26354C]`}
                    >
                      <td className="py-2.5 px-2 text-[#94A3B8] whitespace-nowrap">{member.id}</td>
                      <td className="py-2.5 px-2 font-bold text-[#F8FAFC] whitespace-nowrap">
                        {member.fullName}
                      </td>
                      <td className="py-2.5 px-2 text-[#E2E8F0] whitespace-nowrap text-right" dir="ltr">
                        {member.phoneNumber}
                      </td>
                      <td className="py-2.5 px-2 text-[#E2E8F0] whitespace-nowrap">
                        {member.subscriptionType}
                      </td>
                      <td className="py-2.5 px-2 text-[#E2E8F0] whitespace-nowrap">
                        {formatNumber(member.subscriptionPrice)}
                      </td>
                      <td className="py-2.5 px-2 text-[#CBD5E1] whitespace-nowrap text-right" dir="ltr">
                        {member.startDate}
                      </td>
                      <td className="py-2.5 px-2 text-[#CBD5E1] whitespace-nowrap text-right" dir="ltr">
                        {member.expiryDate}
                      </td>
                      <td className="py-2.5 px-2 font-semibold text-[#F8FAFC] whitespace-nowrap">
                        {getMemberDaysSummary(member, todayIso)}
                      </td>
                      <td className="py-2.5 px-2 whitespace-nowrap">
                        <span
                          className={`inline-block rounded-lg px-2 py-1 text-[11.5px] font-bold text-white whitespace-nowrap ${badgeBg}`}
                        >
                          {getMemberStatusArabic(member, todayIso)}
                        </span>
                      </td>
                      <td className="py-2.5 px-2 whitespace-nowrap">
                        <div className="flex items-center gap-1">
                          <button
                            type="button"
                            onClick={() => onEditMember(member)}
                            aria-label={`تعديل ${member.fullName}`}
                            className="rounded-lg border border-[#334155] bg-[#273549] px-2 py-1 text-[11.5px] font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer"
                          >
                            تعديل
                          </button>
                          <button
                            type="button"
                            onClick={() => onRenewMember(member)}
                            aria-label={`تجديد ${member.fullName}`}
                            className="rounded-lg bg-[#16A34A] px-2 py-1 text-[11.5px] font-bold text-white hover:bg-[#15803D] cursor-pointer"
                          >
                            تجديد
                          </button>
                          <button
                            type="button"
                            onClick={() => onReEnrollFingerprint(member)}
                            aria-label={`البصمة ${member.fullName}`}
                            className="rounded-lg bg-[#F59E0B] px-2 py-1 text-[11.5px] font-bold text-[#0F172A] hover:bg-[#D97706] cursor-pointer"
                          >
                            البصمة
                          </button>
                          <button
                            type="button"
                            onClick={() => onDeleteMember(member)}
                            aria-label={`حذف ${member.fullName}`}
                            className="rounded-lg bg-[#DC2626] px-2 py-1 text-[11.5px] font-bold text-white hover:bg-[#B91C1C] cursor-pointer"
                          >
                            حذف
                          </button>
                        </div>
                      </td>
                    </tr>
                  );
                })
              )}
            </tbody>
          </table>
        </div>
      </div>

      {/* Floating Status Banner */}
      {banner && (
        <div
          role="status"
          className={`fixed bottom-6 left-1/2 -translate-x-1/2 z-40 rounded-xl border px-5 py-3 shadow-2xl text-sm font-bold text-white ${
            banner.isError
              ? 'bg-[#DC2626] border-[#FCA5A5]'
              : 'bg-[#16A34A] border-[#86EFAC]'
          }`}
        >
          {banner.message}
        </div>
      )}
    </div>
  );
};
