import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';
import type { AuditLogEntry } from '../audit/api';

export interface DailyScans { date: string; scans: number }
export interface CategoryScans { name: string; scans: number }
export interface TopCode { id: number; name: string; scans: number }

export interface AnalyticsSummary {
  from: string;
  to: string;
  scans: number;
  previousScans: number;
  filteredBots: number;
  daily: DailyScans[];
  devices: CategoryScans[];
  operatingSystems: CategoryScans[];
  browsers: CategoryScans[];
  countries: CategoryScans[];
  /** Set when the period starts before the kept scan records: categories count only from this day. */
  detailsFrom: string | null;
  topCodes: TopCode[];
}

export interface AnalyticsQuery { from?: string; to?: string; qrCodeId?: number; campaignId?: number; branchId?: number }

export interface Dashboard {
  totalCodes: number;
  staticCodes: number;
  dynamicCodes: number;
  activeDynamicCodes: number;
  campaigns: number;
  scansThisMonth: number;
  monthlyScanLimit: number | null;
  dynamicLimit: number | null;
  planName: string;
  analyticsIncluded: boolean;
  daily: DailyScans[];
  topCodes: TopCode[];
  recentActivity: AuditLogEntry[];
}

export const useAnalytics = (query: AnalyticsQuery) =>
  useQuery({ queryKey: ['analytics', query], queryFn: () => api.get<AnalyticsSummary>('/analytics/summary', query), placeholderData: keepPreviousData });
export const useDashboard = () => useQuery({ queryKey: ['dashboard'], queryFn: () => api.get<Dashboard>('/analytics/dashboard') });
export const exportAnalytics = (query: AnalyticsQuery) => api.download('/analytics/export', query);
