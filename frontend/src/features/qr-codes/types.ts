export type QrType = 'url' | 'text' | 'email' | 'phone' | 'sms' | 'wifi' | 'vcard' | 'social' | 'payment';
export type QrMode = 'static' | 'dynamic';
export type QrStatus = 'active' | 'paused' | 'archived' | 'blocked';
export type ModulePattern = 'square' | 'rounded' | 'dots';
export type EyePattern = 'square' | 'rounded' | 'circle';

export interface QrDesign {
  foregroundColor: string;
  backgroundColor: string;
  eyeColor?: string | null;
  modulePattern: ModulePattern;
  eyePattern: EyePattern;
  frameText?: string | null;
  /** PNG or JPEG data URI. */
  logo?: string | null;
}

export const DEFAULT_DESIGN: QrDesign = {
  foregroundColor: '#000000', backgroundColor: '#FFFFFF', eyeColor: null, modulePattern: 'square', eyePattern: 'square', frameText: null, logo: null,
};

export type QrFields = Record<string, string>;

export interface QrCodeListItem {
  id: number;
  name: string;
  type: QrType;
  mode: QrMode;
  status: QrStatus;
  branchId: number | null;
  branchName: string | null;
  shortUrl: string | null;
  destinationUrl: string | null;
  tags: string[];
  scans: number;
  createdAt: string;
  updatedAt: string;
}

export interface QrCodeDetail extends Omit<QrCodeListItem, 'scans'> {
  /** The exact text in the symbol. */
  content: string;
  fields: QrFields;
  design: QrDesign;
  campaigns: { id: number; name: string }[];
  createdByName: string | null;
  /** Set when the code is printed with a custom domain: the same code on our own domain. */
  standardUrl: string | null;
}

export interface Destination {
  version: number;
  url: string;
  isCurrent: boolean;
  effectiveFrom: string;
  effectiveTo: string | null;
  reason: string | null;
  changedBy: string | null;
}

export interface CreateQrCodeRequest {
  name: string;
  type: QrType;
  mode: QrMode;
  fields: QrFields;
  branchId?: number | null;
  tags?: string[];
  design?: QrDesign;
  campaignId?: number | null;
}

export interface QrCodeQuery {
  pageNumber: number;
  pageSize: number;
  search?: string;
  mode?: QrMode;
  status?: QrStatus;
  branchId?: number;
  campaignId?: number;
  tag?: string;
}
