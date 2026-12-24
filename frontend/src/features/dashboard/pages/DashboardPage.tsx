'use client';

import CampaignIcon from '@mui/icons-material/CampaignOutlined';
import InsightsIcon from '@mui/icons-material/InsightsOutlined';
import LinkIcon from '@mui/icons-material/LinkOutlined';
import QrCodeIcon from '@mui/icons-material/QrCode2Outlined';
import { Alert, Box, Button, LinearProgress, Link, Paper, Typography } from '@mui/material';
import NextLink from 'next/link';
import { useRouter } from 'next/navigation';
import type { ReactNode } from 'react';
import { usePermission } from '../../../core/auth';
import { EmptyState } from '../../../shared/components/EmptyState/EmptyState';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { QueryBoundary } from '../../../shared/components/QueryBoundary/QueryBoundary';
import { KpiRow } from '../../../shared/components/StatCard/StatCard';
import { formatDateTime, formatNumber } from '../../../shared/utils/format';
import { useDashboard } from '../../analytics/api';
import { ScanTrend } from '../../analytics/components/ScanTrend';
import { describeAction } from '../../audit/api';

function Panel({ title, action, children }: { title: string; action?: ReactNode; children: ReactNode }) {
  return (
    <Paper variant="outlined" component="section" sx={{ p: 2.5, borderRadius: 2, minWidth: 0 }}>
      <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'baseline', mb: 1.5 }}><Typography variant="h6" component="h2">{title}</Typography>{action}</Box>
      {children}
    </Paper>
  );
}

function Usage({ label, used, limit }: { label: string; used: number; limit: number | null }) {
  const share = limit ? Math.min((used / limit) * 100, 100) : 0;
  return (
    <Box sx={{ mb: 2 }}>
      <Box sx={{ display: 'flex', justifyContent: 'space-between', mb: 0.75 }}>
        <Typography variant="body2">{label}</Typography>
        <Typography variant="body2" color="textSecondary">{formatNumber(used)}{limit === null ? '' : ` of ${formatNumber(limit)}`}</Typography>
      </Box>
      {limit ? <LinearProgress variant="determinate" value={share} aria-label={label} color={share >= 90 ? 'warning' : 'primary'} sx={{ height: 8, borderRadius: 1 }} /> : null}
    </Box>
  );
}

export function DashboardPage() {
  const router = useRouter();
  const canCreate = usePermission('qr.create');
  const canBill = usePermission('billing.view');
  return (
    <>
      <PageHeader title="Dashboard" />
      <QueryBoundary query={useDashboard()}>
        {(d) => d.totalCodes === 0 ? (
          <Paper variant="outlined" sx={{ borderRadius: 2 }}>
            <EmptyState title="Create your first QR code" description="Link to your menu, take a UPI payment or share your Wi-Fi. Static codes are free." action={canCreate ? { label: 'Create QR code', onClick: () => router.push('/qr-codes/new') } : undefined} />
          </Paper>
        ) : <>
          <KpiRow items={[
            { title: 'QR codes', value: formatNumber(d.totalCodes), icon: <QrCodeIcon />, caption: `${formatNumber(d.staticCodes)} static, ${formatNumber(d.dynamicCodes)} dynamic` },
            { title: 'Active dynamic codes', value: formatNumber(d.activeDynamicCodes), icon: <LinkIcon /> },
            { title: 'Scans this month', value: formatNumber(d.scansThisMonth), icon: <InsightsIcon /> },
            { title: 'Active campaigns', value: formatNumber(d.campaigns), icon: <CampaignIcon /> },
          ]} />
          {d.monthlyScanLimit !== null && d.scansThisMonth > d.monthlyScanLimit ? (
            <Alert severity="warning" sx={{ mb: 2 }} action={canBill ? <Button size="small" color="inherit" component={NextLink} href="/billing">See plans</Button> : undefined}>
              You are over the {formatNumber(d.monthlyScanLimit)} scans a month in the {d.planName} plan. Your codes keep working.
            </Alert>
          ) : null}
          <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: 'minmax(0, 1fr)', lg: 'minmax(0, 2fr) minmax(0, 1fr)' } }}>
            <Panel title="Scans, last 30 days" action={d.analyticsIncluded ? <Link component={NextLink} href="/analytics" variant="body2">Full report</Link> : null}>
              {d.analyticsIncluded ? <ScanTrend data={d.daily} /> : <Typography variant="body2" color="textSecondary">Scan reports aren’t available for your plan or role.</Typography>}
            </Panel>
            <Panel title={`${d.planName} plan`} action={canBill ? <Link component={NextLink} href="/billing" variant="body2">Billing</Link> : null}>
              <Usage label="Dynamic QR codes" used={d.dynamicCodes} limit={d.dynamicLimit} />
              <Usage label="Scans this month" used={d.scansThisMonth} limit={d.monthlyScanLimit} />
            </Panel>
            <Panel title="Recent activity">
              {d.recentActivity.length === 0 ? <Typography variant="body2" color="textSecondary">Nothing to show.</Typography> : d.recentActivity.map((a) => (
                <Box key={a.id} sx={{ display: 'flex', justifyContent: 'space-between', gap: 2, py: 0.75 }}>
                  <Typography variant="body2">{describeAction(a.action)}{a.actorName ? <Box component="span" sx={{ color: 'text.secondary' }}> by {a.actorName}</Box> : null}</Typography>
                  <Typography variant="body2" color="textSecondary" sx={{ whiteSpace: 'nowrap' }}>{formatDateTime(a.occurredAt)}</Typography>
                </Box>
              ))}
            </Panel>
            <Panel title="Top QR codes, last 30 days">
              {d.topCodes.length === 0 ? <Typography variant="body2" color="textSecondary">No scans yet.</Typography> : d.topCodes.map((c) => (
                <Box key={c.id} sx={{ display: 'flex', justifyContent: 'space-between', gap: 2, py: 0.75 }}>
                  <Link component={NextLink} href={`/qr-codes/${c.id}`} variant="body2" underline="hover" noWrap>{c.name}</Link>
                  <Typography variant="body2">{formatNumber(c.scans)}</Typography>
                </Box>
              ))}
            </Panel>
          </Box>
        </>}
      </QueryBoundary>
    </>
  );
}
