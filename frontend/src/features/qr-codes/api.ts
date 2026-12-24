import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';
import type { PagedResult } from '../../core/types';
import type { CreateQrCodeRequest, Destination, QrCodeDetail, QrCodeListItem, QrCodeQuery, QrDesign, QrStatus } from './types';

export const qrCodesApi = {
  list: (query: QrCodeQuery) => api.get<PagedResult<QrCodeListItem>>('/qr-codes', query),
  get: (id: number) => api.get<QrCodeDetail>(`/qr-codes/${id}`),
  create: (body: CreateQrCodeRequest) => api.post<QrCodeDetail>('/qr-codes', body),
  update: (id: number, body: { name: string; branchId: number | null; tags: string[] }) => api.put<QrCodeDetail>(`/qr-codes/${id}`, body),
  updateDesign: (id: number, design: QrDesign) => api.put<QrCodeDetail>(`/qr-codes/${id}/design`, design),
  changeDestination: (id: number, body: { url: string; reason?: string }) => api.put<QrCodeDetail>(`/qr-codes/${id}/destination`, body),
  changeStatus: (id: number, status: QrStatus) => api.put<QrCodeDetail>(`/qr-codes/${id}/status`, { status }),
};

export const useQrCodes = (query: QrCodeQuery, enabled = true) =>
  useQuery({ queryKey: ['qr-codes', 'list', query], queryFn: () => qrCodesApi.list(query), placeholderData: keepPreviousData, enabled });
export const useQrCode = (id: number) => useQuery({ queryKey: ['qr-codes', id], queryFn: () => qrCodesApi.get(id) });
export const useDestinations = (id: number, enabled: boolean) =>
  useQuery({ queryKey: ['qr-codes', id, 'destinations'], queryFn: () => api.get<Destination[]>(`/qr-codes/${id}/destinations`), enabled });
export const useTags = () => useQuery({ queryKey: ['qr-codes', 'tags'], queryFn: () => api.get<string[]>('/qr-codes/tags') });
