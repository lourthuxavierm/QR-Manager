import { useQuery } from '@tanstack/react-query';
import { api } from '../../core/api';

export interface Brand { name: string; logo: string | null; accentColor: string; supportUrl: string | null }
export interface Branding { included: boolean; brand: Brand | null }
export interface Workspace { brand: Brand | null; shortLinkStart: string }
export interface DnsRecord { type: string; name: string; value: string; found: boolean | null }
export interface CustomDomain {
  id: number; name: string; status: 'pending' | 'verified' | 'revoked'; isDefault: boolean; isRetired: boolean;
  verifiedAt: string | null; lastCheckedAt: string | null; failingSince: string | null; codeCount: number; records: DnsRecord[];
}
export interface DomainList { included: boolean; limit: number; standardHost: string; domains: CustomDomain[] }

export const brandingApi = {
  save: (brand: Brand) => api.put<Branding>('/branding', brand),
  reset: () => api.delete('/branding'),
  addDomain: (domain: string) => api.post<CustomDomain>('/domains', { domain }),
  checkDomain: (id: number) => api.post<{ domain: CustomDomain; problem: string | null }>(`/domains/${id}/check`),
  setDefaultDomain: (domainId: number | null) => api.put('/domains/default', { domainId }),
  setRetired: (id: number, retired: boolean) => api.put(`/domains/${id}/retired`, { retired }),
  removeDomain: (id: number) => api.delete(`/domains/${id}`),
};
export const useBranding = () => useQuery({ queryKey: ['branding', 'settings'], queryFn: () => api.get<Branding>('/branding') });
export const useDomains = () => useQuery({ queryKey: ['domains'], queryFn: () => api.get<DomainList>('/domains') });
/** For every member: the brand in the sidebar and how new short links start. Rarely changes, and nothing depends on it loading. */
export const useWorkspace = () => useQuery({ queryKey: ['branding', 'workspace'], queryFn: () => api.get<Workspace>('/branding/workspace'), staleTime: 10 * 60_000 });
