import type { ReactNode } from 'react';
import { AuthGuard } from '../../core/auth/AuthGuard';
import { AppShell } from '../../layouts/AppShell/AppShell';

export default function AppLayout({ children }: { children: ReactNode }) {
  return <AuthGuard><AppShell>{children}</AppShell></AuthGuard>;
}
