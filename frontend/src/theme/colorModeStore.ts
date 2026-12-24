import { useMediaQuery } from '@mui/material';
import { useSyncExternalStore } from 'react';
import { create } from 'zustand';
import { persist } from 'zustand/middleware';
import type { ColorMode } from './palette';

export type ColorModePreference = ColorMode | 'system';

interface ColorModeState {
  preference: ColorModePreference;
  setPreference: (preference: ColorModePreference) => void;
}

/** The user's Light / Dark / System choice, kept in this browser. */
export const useColorModeStore = create<ColorModeState>()(
  persist(
    (set) => ({
      preference: 'system',
      setPreference: (preference) => set({ preference }),
    }),
    { name: 'qrmanager-color-mode' },
  ),
);

const noSubscription = () => () => {};

/** The mode to render: the person's choice, or the operating system's. The first render is light, as on the server. */
export function useResolvedColorMode(): ColorMode {
  const mounted = useSyncExternalStore(noSubscription, () => true, () => false);
  const preference = useColorModeStore((s) => s.preference);
  const prefersDark = useMediaQuery('(prefers-color-scheme: dark)');
  if (!mounted) return 'light';
  if (preference === 'system') return prefersDark ? 'dark' : 'light';
  return preference;
}
