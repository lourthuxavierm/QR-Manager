import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';
import type { PagedResult } from '../../core/types';

export interface Campaign {
  id: number;
  name: string;
  code: string | null;
  description: string | null;
  branchId: number | null;
  branchName: string | null;
  startsAt: string | null;
  endsAt: string | null;
  status: 'draft' | 'active' | 'inactive' | 'archived';
  qrCodeCount: number;
  scans: number;
}

export type SaveCampaign = Pick<Campaign, 'name' | 'code' | 'description' | 'branchId' | 'startsAt' | 'endsAt'>;

export const campaignsApi = {
  save: (id: number | null, body: SaveCampaign) => (id ? api.put<Campaign>(`/campaigns/${id}`, body) : api.post<Campaign>('/campaigns', body)),
  changeStatus: (id: number, status: Campaign['status']) => api.put<Campaign>(`/campaigns/${id}/status`, { status }),
  addCodes: (id: number, qrCodeIds: number[]) => api.post(`/campaigns/${id}/qr-codes`, { qrCodeIds }),
  removeCode: (id: number, qrCodeId: number) => api.delete(`/campaigns/${id}/qr-codes/${qrCodeId}`),
};

export const useCampaigns = (query: { pageNumber: number; pageSize: number; search?: string }, enabled = true) =>
  useQuery({ queryKey: ['campaigns', 'list', query], queryFn: () => api.get<PagedResult<Campaign>>('/campaigns', query), placeholderData: keepPreviousData, enabled });
export const useCampaign = (id: number) => useQuery({ queryKey: ['campaigns', id], queryFn: () => api.get<Campaign>(`/campaigns/${id}`) });
