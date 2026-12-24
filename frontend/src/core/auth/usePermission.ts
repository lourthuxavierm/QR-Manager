import { useAuthStore } from './authStore';

/** True when the signed-in person holds the permission, e.g. "qr.create". */
export function usePermission(code: string): boolean {
  return useAuthStore((s) => s.permissionSet.has(code));
}
