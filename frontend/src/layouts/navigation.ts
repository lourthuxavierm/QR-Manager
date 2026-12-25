import AccountTreeIcon from '@mui/icons-material/AccountTreeOutlined';
import AddBoxIcon from '@mui/icons-material/AddBoxOutlined';
import AdminPanelSettingsIcon from '@mui/icons-material/AdminPanelSettingsOutlined';
import BusinessIcon from '@mui/icons-material/BusinessOutlined';
import CampaignIcon from '@mui/icons-material/CampaignOutlined';
import CreditCardIcon from '@mui/icons-material/CreditCardOutlined';
import DashboardIcon from '@mui/icons-material/DashboardOutlined';
import GppMaybeIcon from '@mui/icons-material/GppMaybeOutlined';
import LanguageIcon from '@mui/icons-material/LanguageOutlined';
import WebhookIcon from '@mui/icons-material/WebhookOutlined';
import GroupIcon from '@mui/icons-material/GroupOutlined';
import HistoryIcon from '@mui/icons-material/HistoryOutlined';
import InsightsIcon from '@mui/icons-material/InsightsOutlined';
import KeyIcon from '@mui/icons-material/KeyOutlined';
import PaletteIcon from '@mui/icons-material/PaletteOutlined';
import PaymentsIcon from '@mui/icons-material/PaymentsOutlined';
import StorefrontIcon from '@mui/icons-material/StorefrontOutlined';
import QrCodeIcon from '@mui/icons-material/QrCode2Outlined';
import UploadFileIcon from '@mui/icons-material/UploadFileOutlined';
import type { ElementType } from 'react';

export interface NavItem {
  label: string;
  href: string;
  icon: ElementType;
  /** Permission needed to open the page; the API checks it again. */
  permission?: string;
  platformOnly?: boolean;
}

export interface NavSection {
  label: string;
  items: NavItem[];
}

export const NAVIGATION: NavSection[] = [
  { label: '', items: [{ label: 'Dashboard', href: '/', icon: DashboardIcon, permission: 'qr.view' }] },
  {
    label: 'QR codes',
    items: [
      { label: 'Create QR code', href: '/qr-codes/new', icon: AddBoxIcon, permission: 'qr.create' },
      { label: 'My QR codes', href: '/qr-codes', icon: QrCodeIcon, permission: 'qr.view' },
      { label: 'Templates', href: '/templates', icon: PaletteIcon, permission: 'template.view' },
      { label: 'Bulk generation', href: '/bulk', icon: UploadFileIcon, permission: 'bulk.manage' },
    ],
  },
  {
    label: 'Marketing',
    items: [
      { label: 'Campaigns', href: '/campaigns', icon: CampaignIcon, permission: 'campaign.view' },
      { label: 'Analytics', href: '/analytics', icon: InsightsIcon, permission: 'analytics.view' },
    ],
  },
  {
    label: 'Organization',
    items: [
      { label: 'Profile', href: '/organization', icon: BusinessIcon, permission: 'organization.view' },
      { label: 'Domains and branding', href: '/branding', icon: LanguageIcon, permission: 'branding.manage' },
      { label: 'Branches', href: '/branches', icon: AccountTreeIcon, permission: 'branches.view' },
      { label: 'Members', href: '/members', icon: GroupIcon, permission: 'users.view' },
      { label: 'Roles', href: '/roles', icon: AdminPanelSettingsIcon, permission: 'users.view' },
      { label: 'Audit log', href: '/audit-log', icon: HistoryIcon, permission: 'audit.view' },
    ],
  },
  {
    label: 'Account',
    items: [
      { label: 'Billing', href: '/billing', icon: CreditCardIcon, permission: 'billing.view' },
      { label: 'API keys', href: '/api-keys', icon: KeyIcon, permission: 'api.manage' },
      { label: 'Webhooks', href: '/webhooks', icon: WebhookIcon, permission: 'webhooks.manage' },
    ],
  },
  {
    label: 'Platform',
    items: [
      { label: 'Safety', href: '/platform/safety', icon: GppMaybeIcon, platformOnly: true },
      { label: 'Customers', href: '/platform/customers', icon: StorefrontIcon, platformOnly: true },
      { label: 'Payments', href: '/platform/payments', icon: PaymentsIcon, platformOnly: true },
    ],
  },
];

interface Viewer {
  permissions: ReadonlySet<string>;
  isPlatformAdmin: boolean;
}

export const canOpen = (item: NavItem, viewer: Viewer) =>
  item.platformOnly ? viewer.isPlatformAdmin : !item.permission || viewer.permissions.has(item.permission);

export function visibleNavigation(viewer: Viewer): NavSection[] {
  return NAVIGATION.map((s) => ({ ...s, items: s.items.filter((i) => canOpen(i, viewer)) })).filter((s) => s.items.length > 0);
}

/** The most specific entry for a path: /qr-codes/new is its own page, /qr-codes/12 belongs to the library. */
export function activeItem(pathname: string): NavItem | undefined {
  return NAVIGATION.flatMap((s) => s.items)
    .filter((i) => (i.href === '/' ? pathname === '/' : pathname === i.href || pathname.startsWith(`${i.href}/`)))
    .sort((a, b) => b.href.length - a.href.length)[0];
}
