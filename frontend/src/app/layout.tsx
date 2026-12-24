import type { Metadata } from 'next';
import type { ReactNode } from 'react';
import '@fontsource-variable/inter';
import '../index.css';
import { AppProviders } from '../providers/AppProviders';

export const metadata: Metadata = {
  title: { default: 'Antony QR Manager', template: '%s | Antony QR Manager' },
  description: 'Create, customize, manage and measure QR codes.',
  icons: { icon: '/favicon.svg' },
};

export default function RootLayout({ children }: { children: ReactNode }) {
  return <html lang="en"><body><AppProviders>{children}</AppProviders></body></html>;
}
