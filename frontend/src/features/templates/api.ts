import { useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';
import type { QrDesign } from '../qr-codes/types';

export interface Template { id: number; name: string; description: string | null; design: QrDesign; isPlatform: boolean }

export const templatesApi = {
  save: (id: number | null, body: { name: string; description: string | null; design: QrDesign }) => (id ? api.put<Template>(`/templates/${id}`, body) : api.post<Template>('/templates', body)),
  archive: (id: number) => api.delete(`/templates/${id}`),
};

export const useTemplates = (enabled = true) => useQuery({ queryKey: ['templates'], queryFn: () => api.get<Template[]>('/templates'), enabled });
