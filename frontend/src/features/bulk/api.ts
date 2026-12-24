import { useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';
import type { QrDesign } from '../qr-codes/types';

export interface BulkRow { row: number; name: string | null; url: string | null; mode: string; valid: boolean; error: string | null }
export interface BulkResult { jobId: number | null; total: number; valid: number; invalid: number; rows: BulkRow[] }
export interface BulkJob { id: number; name: string; status: string; total: number; processed: number; failed: number; createdAt: string; completedAt: string | null }
export interface BulkRequest { jobName: string; csv: string; branchId: number | null; design?: QrDesign; validateOnly: boolean }

export const bulkApi = {
  run: (body: BulkRequest) => api.post<BulkResult>('/bulk-jobs', body),
  download: (id: number, format: 'svg' | 'png') => api.download(`/bulk-jobs/${id}/download`, { format }),
};
export const useBulkJobs = () => useQuery({ queryKey: ['bulk-jobs'], queryFn: () => api.get<BulkJob[]>('/bulk-jobs') });
