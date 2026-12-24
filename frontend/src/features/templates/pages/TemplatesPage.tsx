'use client';

import { Box, Button, Paper, TextField, Typography } from '@mui/material';
import { useState } from 'react';
import { usePermission } from '../../../core/auth';
import { ConfirmDialog } from '../../../shared/components/ConfirmDialog/ConfirmDialog';
import { FormDrawer } from '../../../shared/components/FormDrawer/FormDrawer';
import { PageHeader } from '../../../shared/components/PageHeader/PageHeader';
import { ErrorNotice } from '../../../shared/components/PlanNotice/PlanNotice';
import { QueryBoundary } from '../../../shared/components/QueryBoundary/QueryBoundary';
import { useSave } from '../../../shared/hooks/useSave';
import { DesignEditor } from '../../qr-codes/components/DesignEditor';
import { QrImage, useQrSvg } from '../../qr-codes/components/QrPreview';
import { designProblem } from '../../qr-codes/qrRenderer';
import { DEFAULT_DESIGN } from '../../qr-codes/types';
import type { QrDesign } from '../../qr-codes/types';
import { templatesApi, useTemplates } from '../api';
import type { Template } from '../api';

const SAMPLE = 'https://example.com';

export function TemplatesPage() {
  const canManage = usePermission('template.manage');
  const [editing, setEditing] = useState<Template | 'new' | null>(null);
  const [archiving, setArchiving] = useState<Template | null>(null);
  const archive = useSave({ save: (t: Template) => templatesApi.archive(t.id), refresh: ['templates'], success: 'Template archived.', onDone: () => setArchiving(null) });
  return (
    <>
      <PageHeader title="Templates" description="Save a design once and use it for every new code." actions={canManage ? <Button variant="contained" onClick={() => setEditing('new')}>New template</Button> : null} />
      <QueryBoundary query={useTemplates()} empty={{ title: 'No templates yet', description: 'Create one with your brand colours and logo.', action: canManage ? { label: 'New template', onClick: () => setEditing('new') } : undefined }}>
        {(templates) => (
          <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: 'repeat(auto-fill, minmax(220px, 1fr))' }}>
            {templates.map((t) => (
              <Paper key={t.id} variant="outlined" sx={{ p: 2, borderRadius: 2 }}>
                <Sample design={t.design} name={t.name} />
                <Typography sx={{ fontWeight: 600, mt: 1.5 }} noWrap>{t.name}</Typography>
                <Typography variant="body2" color="textSecondary">{t.description ?? (t.isPlatform ? 'Built in' : '\u00A0')}</Typography>
                {canManage && !t.isPlatform ? <Box sx={{ mt: 1, ml: -1 }}><Button size="small" onClick={() => setEditing(t)}>Edit</Button><Button size="small" color="error" onClick={() => setArchiving(t)}>Archive</Button></Box> : null}
              </Paper>
            ))}
          </Box>
        )}
      </QueryBoundary>
      {editing ? <TemplateForm template={editing === 'new' ? null : editing} onClose={() => setEditing(null)} /> : null}
      <ConfirmDialog open={!!archiving} danger title="Archive this template?" message={<><ErrorNotice error={archive.error} />Codes made with it don’t change.</>} confirmLabel="Archive" loading={archive.isPending} onConfirm={() => archiving && archive.mutate(archiving)} onCancel={() => setArchiving(null)} />
    </>
  );
}

function Sample({ design, name }: { design: QrDesign; name: string }) {
  return <QrImage svg={useQrSvg(SAMPLE, design)} alt={`${name} sample`} size={180} />;
}

function TemplateForm({ template, onClose }: { template: Template | null; onClose: () => void }) {
  const [name, setName] = useState(template?.name ?? '');
  const [description, setDescription] = useState(template?.description ?? '');
  const [design, setDesign] = useState(template?.design ?? DEFAULT_DESIGN);
  const save = useSave({ save: () => templatesApi.save(template?.id ?? null, { name, description: description || null, design }), refresh: ['templates'], success: 'Template saved.', onDone: onClose });
  return (
    <FormDrawer open title={template ? 'Edit template' : 'New template'} onClose={onClose} onSubmit={() => save.mutate()} isLoading={save.isPending} submitDisabled={!!designProblem(design)}>
      <ErrorNotice error={save.error} />
      <Box sx={{ display: 'grid', gap: 2.5, pt: 1 }}>
        <TextField label="Name" required value={name} onChange={(e) => setName(e.target.value)} slotProps={{ htmlInput: { maxLength: 160 } }} />
        <TextField label="Description" value={description} onChange={(e) => setDescription(e.target.value)} slotProps={{ htmlInput: { maxLength: 500 } }} />
        <Sample design={design} name="Design" />
        <DesignEditor design={design} onChange={setDesign} />
      </Box>
    </FormDrawer>
  );
}
