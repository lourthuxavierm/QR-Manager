import { activeItem, visibleNavigation } from './navigation';

const labels = (permissions: string[], isPlatformAdmin = false) => visibleNavigation({ permissions: new Set(permissions), isPlatformAdmin }).flatMap((s) => s.items.map((i) => i.label));

describe('navigation', () => {
  it('shows only pages the person may open', () => {
    expect(labels(['qr.view'])).toEqual(['Dashboard', 'My QR codes']);
    expect(labels(['billing.view'], true)).toEqual(['Billing', 'Safety', 'Customers', 'Payments']);
  });

  it('matches the most specific page', () => {
    expect(activeItem('/qr-codes/new')?.label).toBe('Create QR code');
    expect(activeItem('/qr-codes/12')?.label).toBe('My QR codes');
    expect(activeItem('/')?.label).toBe('Dashboard');
    expect(activeItem('/account')).toBeUndefined();
  });
});
