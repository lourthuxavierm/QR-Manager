import type { QrType } from './types';

export interface ContentField {
  key: string;
  label: string;
  required?: boolean;
  multiline?: boolean;
  placeholder?: string;
  helper?: string;
  options?: { value: string; label: string }[];
  type?: string;
}

/** Field keys are the API's (QrContent.cs), which checks the values and builds the text in the code. */
export const CONTENT_TYPES: Record<QrType, { label: string; hint: string; canBeDynamic?: boolean; fields: ContentField[] }> = {
  url: { label: 'Website', hint: 'Opens a web page', canBeDynamic: true, fields: [{ key: 'url', label: 'Link', required: true, placeholder: 'https://example.com/menu' }] },
  social: { label: 'Social link', hint: 'Instagram, Google review, WhatsApp link', canBeDynamic: true, fields: [{ key: 'url', label: 'Profile or review link', required: true, placeholder: 'https://instagram.com/yourshop' }] },
  payment: {
    label: 'UPI payment', hint: 'Opens a UPI app with your details',
    fields: [
      { key: 'upiId', label: 'UPI ID', required: true, placeholder: 'shop@bank' },
      { key: 'payeeName', label: 'Payee name', required: true },
      { key: 'amount', label: 'Amount in ₹', helper: 'Leave empty to let the customer enter it' },
      { key: 'note', label: 'Note' },
    ],
  },
  wifi: {
    label: 'Wi-Fi', hint: 'Joins a network',
    fields: [
      { key: 'ssid', label: 'Network name', required: true },
      { key: 'security', label: 'Security', options: [{ value: 'WPA', label: 'WPA / WPA2 / WPA3' }, { value: 'WEP', label: 'WEP' }, { value: 'none', label: 'No password' }] },
      { key: 'password', label: 'Password', helper: 'Anyone who scans the code can read the password' },
      { key: 'hidden', label: 'Network visibility', options: [{ value: 'false', label: 'Visible network' }, { value: 'true', label: 'Hidden network' }] },
    ],
  },
  vcard: {
    label: 'Contact card', hint: 'Saves a contact',
    fields: [
      { key: 'name', label: 'Name', required: true }, { key: 'phone', label: 'Phone' }, { key: 'email', label: 'Email' }, { key: 'organization', label: 'Company' },
      { key: 'title', label: 'Job title' }, { key: 'website', label: 'Website' }, { key: 'address', label: 'Address', multiline: true },
    ],
  },
  phone: { label: 'Phone', hint: 'Starts a call', fields: [{ key: 'phone', label: 'Phone number', required: true, placeholder: '+91 98765 43210' }] },
  sms: { label: 'SMS', hint: 'Starts a text message', fields: [{ key: 'phone', label: 'Phone number', required: true, placeholder: '+91 98765 43210' }, { key: 'message', label: 'Message', multiline: true }] },
  email: { label: 'Email', hint: 'Starts an email', fields: [{ key: 'email', label: 'Email', required: true }, { key: 'subject', label: 'Subject' }, { key: 'body', label: 'Message', multiline: true }] },
  text: { label: 'Text', hint: 'Shows a text', fields: [{ key: 'text', label: 'Text', required: true, multiline: true }] },
};

export const defaultFields = (type: QrType) => Object.fromEntries(CONTENT_TYPES[type].fields.filter((f) => f.options).map((f) => [f.key, f.options![0].value]));
