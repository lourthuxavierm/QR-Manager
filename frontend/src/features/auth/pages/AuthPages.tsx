'use client';

import { Alert, Link, MenuItem, TextField } from '@mui/material';
import { useMutation, useQuery } from '@tanstack/react-query';
import NextLink from 'next/link';
import { useRouter, useSearchParams } from 'next/navigation';
import { useState } from 'react';
import { api } from '../../../core/api';
import type { SignInResponse } from '../../../core/api';
import { LoadingSpinner } from '../../../shared/components/LoadingSpinner/LoadingSpinner';
import { AuthForm, AuthMessage } from '../AuthForm';
import { GoogleButton } from '../GoogleButton';
import { TwoStepForm } from '../TwoStepForm';
import { useSignIn } from '../useSignIn';
import { safePath, useLinkToken } from '../useLinkToken';

const PASSWORD_HINT = 'At least 10 characters';
const link = (href: string, text: string) => <Link component={NextLink} href={href}>{text}</Link>;

export function LoginPage() {
  const query = useSearchParams();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const next = safePath(query.get('next'));
  const signIn = useSignIn(() => api.post<SignInResponse>('/auth/login', { email, password }), next);
  if (signIn.challenge) return <TwoStepForm challenge={signIn.challenge} onSession={signIn.finish} onRestart={signIn.restart} />;
  return (
    <AuthForm title="Sign in" submitLabel="Sign in" busy={signIn.isPending} error={signIn.error} onSubmit={() => signIn.mutate()} footer={<><GoogleButton label="Sign in with Google" next={next} />New here? {link('/signup', 'Create an account')}</>}>
      {query.has('changed') ? <Alert severity="success">Your password was changed. Sign in with the new one.</Alert> : null}
      <TextField type="email" label="Email" required autoFocus autoComplete="username" value={email} onChange={(e) => setEmail(e.target.value)} />
      <TextField type="password" label="Password" required autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} />
      <Link component={NextLink} href="/forgot-password" variant="body2">Forgot your password?</Link>
    </AuthForm>
  );
}

export function SignupPage() {
  const [form, setForm] = useState({ name: '', organizationName: '', email: '' });
  const send = useMutation({ mutationFn: () => api.post('/auth/signup', form) });
  const field = (key: keyof typeof form) => ({ value: form[key], required: true, onChange: (e: { target: { value: string } }) => setForm({ ...form, [key]: e.target.value }) });
  if (send.isSuccess) return <AuthMessage title="Check your email">We sent a link to {form.email}. Open it within 24 hours to choose a password. If it isn’t there, look in your spam folder.</AuthMessage>;
  return (
    <AuthForm title="Create an account" description="Static QR codes are free, with no expiry." submitLabel="Continue" busy={send.isPending} error={send.error} onSubmit={() => send.mutate()} footer={<><GoogleButton label="Sign up with Google" />Have an account? {link('/login', 'Sign in')}</>}>
      <TextField label="Your name" autoFocus autoComplete="name" {...field('name')} />
      <TextField label="Business name" autoComplete="organization" {...field('organizationName')} />
      <TextField type="email" label="Email" autoComplete="email" {...field('email')} />
    </AuthForm>
  );
}

export function ConfirmSignupPage() {
  const token = useLinkToken();
  const [password, setPassword] = useState('');
  const confirm = useSignIn(() => api.post<SignInResponse>('/auth/signup/confirm', { token, password }));
  if (token === undefined) return <LoadingSpinner />;
  if (!token) return <AuthMessage title="This link is incomplete">Open the link from the email again, or {link('/signup', 'sign up again')}.</AuthMessage>;
  return (
    <AuthForm title="Choose a password" description="Your email is confirmed." submitLabel="Create account" busy={confirm.isPending} error={confirm.error} onSubmit={() => confirm.mutate()}>
      <TextField type="password" label="Password" required autoFocus autoComplete="new-password" helperText={PASSWORD_HINT} value={password} onChange={(e) => setPassword(e.target.value)} />
    </AuthForm>
  );
}

export function ForgotPasswordPage() {
  const [email, setEmail] = useState('');
  const send = useMutation({ mutationFn: () => api.post('/auth/forgot-password', { email }) });
  if (send.isSuccess) return <AuthMessage title="Check your email">If {email} has an account, we sent a link that works for one hour.</AuthMessage>;
  return (
    <AuthForm title="Reset your password" description="We will email you a link." submitLabel="Send link" busy={send.isPending} error={send.error} onSubmit={() => send.mutate()} footer={link('/login', 'Back to sign in')}>
      <TextField type="email" label="Email" required autoFocus autoComplete="username" value={email} onChange={(e) => setEmail(e.target.value)} />
    </AuthForm>
  );
}

export function ResetPasswordPage() {
  const router = useRouter();
  const token = useLinkToken();
  const [password, setPassword] = useState('');
  const reset = useMutation({ mutationFn: () => api.post('/auth/reset-password', { token, password }), onSuccess: () => router.replace('/login?changed=1') });
  if (token === undefined) return <LoadingSpinner />;
  if (!token) return <AuthMessage title="This link is incomplete">Open the link from the email again, or {link('/forgot-password', 'ask for a new one')}.</AuthMessage>;
  return (
    <AuthForm title="Choose a new password" submitLabel="Change password" busy={reset.isPending} error={reset.error} onSubmit={() => reset.mutate()}>
      <TextField type="password" label="New password" required autoFocus autoComplete="new-password" helperText={PASSWORD_HINT} value={password} onChange={(e) => setPassword(e.target.value)} />
    </AuthForm>
  );
}

interface InvitationPreview { organizationName: string; email: string; hasAccount: boolean; hasPassword: boolean }

export function AcceptInvitePage() {
  const token = useLinkToken();
  const [name, setName] = useState('');
  const [password, setPassword] = useState('');
  const accept = useSignIn(() => api.post<SignInResponse>('/auth/invitations/accept', { token, name, password }));
  // Joining uses the invitation up and drops cached data: asking about it again would only show an error.
  const invitation = useQuery({ queryKey: ['invitation', token], queryFn: () => api.post<InvitationPreview>('/auth/invitations/preview', { token: token! }), enabled: !!token && !accept.isPending && !accept.isSuccess });
  if (accept.challenge) return <TwoStepForm challenge={accept.challenge} onSession={accept.finish} onRestart={null} />;
  if (token === null || invitation.error) return <AuthMessage title="This invitation doesn’t work">It may have expired or been used. Ask the person who invited you for a new one.</AuthMessage>;
  if (!invitation.data) return <LoadingSpinner />;
  const { organizationName, email, hasAccount, hasPassword } = invitation.data;
  const google = <GoogleButton label="Continue with Google" invitationToken={token} />;
  if (hasAccount && !hasPassword) return <AuthMessage title={`Join ${organizationName}`}>Your account {email} has no password. Continue with Google, or {link('/forgot-password', 'set a password')} and open the invitation again.{google}</AuthMessage>;
  return (
    <AuthForm title={`Join ${organizationName}`} description={email} submitLabel="Join" busy={accept.isPending} error={accept.error} onSubmit={() => accept.mutate()} footer={google}>
      {hasAccount ? null : <TextField label="Your name" required autoFocus autoComplete="name" value={name} onChange={(e) => setName(e.target.value)} />}
      <TextField type="password" label="Password" required autoFocus={hasAccount} autoComplete={hasAccount ? 'current-password' : 'new-password'} helperText={hasAccount ? 'Use the password of your existing account' : PASSWORD_HINT} value={password} onChange={(e) => setPassword(e.target.value)} />
    </AuthForm>
  );
}

const REASONS = ['Phishing or scam', 'Malware', 'Illegal content', 'Pretends to be someone else', 'Something else'];

export function ReportPage() {
  const [form, setForm] = useState({ shortCode: '', reason: REASONS[0], details: '', email: '' });
  const send = useMutation({ mutationFn: () => api.post('/public/abuse-reports', form) });
  const field = (key: keyof typeof form) => ({ value: form[key], onChange: (e: { target: { value: string } }) => setForm({ ...form, [key]: e.target.value }) });
  if (send.isSuccess) return <AuthMessage title="Thank you">We will review this link and block it if it breaks our rules.</AuthMessage>;
  return (
    <AuthForm title="Report a QR code" description="Tell us about a code that leads somewhere harmful." submitLabel="Send report" busy={send.isPending} error={send.error} onSubmit={() => send.mutate()}>
      <TextField label="Short link" required placeholder="https://…/r/AbC123xy" helperText="The link your phone showed when you scanned the code" {...field('shortCode')} />
      <TextField select label="Problem" {...field('reason')}>{REASONS.map((r) => <MenuItem key={r} value={r}>{r}</MenuItem>)}</TextField>
      <TextField label="Details" multiline minRows={3} {...field('details')} slotProps={{ htmlInput: { maxLength: 2000 } }} />
      <TextField type="email" label="Your email (optional)" {...field('email')} />
    </AuthForm>
  );
}
