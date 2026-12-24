'use client';

import { Link, TextField } from '@mui/material';
import NextLink from 'next/link';
import { useRouter, useSearchParams } from 'next/navigation';
import { useEffect, useRef, useState } from 'react';
import { api, getErrorMessage } from '../../../core/api';
import type { SessionResponse, SignInResponse } from '../../../core/api';
import { startSession } from '../../../core/auth/session';
import { LoadingSpinner } from '../../../shared/components/LoadingSpinner/LoadingSpinner';
import { AuthForm, AuthMessage } from '../AuthForm';
import { TwoStepForm } from '../TwoStepForm';
import { safePath } from '../useLinkToken';

interface GoogleResult {
  status: 'signed_in' | 'two_step' | 'password_required' | 'organization_required';
  next: string;
  email: string | null;
  name: string | null;
  hasPassword: boolean;
  session: SignInResponse | null;
}

interface Missing { password?: string; organizationName?: string; name?: string }

const PROBLEMS: Record<string, string> = {
  cancelled: 'You closed the Google sign-in. No one was signed in.',
  expired: 'This sign-in has expired or was opened in another browser.',
  failed: 'Google sign-in didn’t work.',
};

const complete = (missing: Missing) => api.post<GoogleResult>('/auth/google/complete', missing);
const toLogin = <Link component={NextLink} href="/login">Back to sign in</Link>;

/** Where Google sends people back to. The answer waits in a cookie that only the API can read; this page asks what it means. */
export function GoogleSignInPage() {
  const router = useRouter();
  const problem = useSearchParams().get('problem');
  const asked = useRef(false);
  const [result, setResult] = useState<GoogleResult | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const [password, setPassword] = useState('');
  const [organizationName, setOrganizationName] = useState('');
  const [name, setName] = useState('');

  useEffect(() => {
    // Once, also when React runs effects twice in development: the answer can be used only once.
    if (problem || asked.current) return;
    asked.current = true;
    complete({}).then((first) => { setResult(first); setName(first.name ?? ''); }, setError);
  }, [problem]);

  const session = result?.status === 'signed_in' ? result.session : null;
  const next = safePath(result?.next ?? null);
  useEffect(() => {
    if (!session?.accessToken || !session.user) return;
    startSession({ accessToken: session.accessToken, user: session.user });
    router.replace(next);
  }, [session, next, router]);

  const send = async (missing: Missing) => {
    setBusy(true);
    setError(null);
    try {
      setResult(await complete(missing));
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  if (problem) return <AuthMessage title="You are not signed in">{PROBLEMS[problem] ?? PROBLEMS.failed} {toLogin}, or open your invitation again.</AuthMessage>;
  if (!result) return error ? <AuthMessage title="You are not signed in">{getErrorMessage(error)} {toLogin}</AuthMessage> : <LoadingSpinner />;

  if (result.status === 'two_step' && result.session?.twoStep)
    return <TwoStepForm challenge={result.session.twoStep} onRestart={null} onSession={(s: SessionResponse) => { startSession(s); router.replace(next); }} />;

  if (result.status === 'password_required') {
    if (!result.hasPassword) return <AuthMessage title="Set a password first">An account for {result.email} exists, but it uses another Google account and has no password. <Link component={NextLink} href="/forgot-password">Set a password</Link>, then try again.</AuthMessage>;
    return (
      <AuthForm title="You already have an account" description={`Enter the password of ${result.email} once. After that you can sign in with Google.`} submitLabel="Link and sign in" busy={busy} error={error} onSubmit={() => void send({ password })}
        footer={<Link component={NextLink} href="/forgot-password">Forgot your password?</Link>}>
        <TextField type="password" label="Password" required autoFocus autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} />
      </AuthForm>
    );
  }

  if (result.status === 'organization_required')
    return (
      <AuthForm title="Almost done" description={`We will create an account for ${result.email}.`} submitLabel="Create account" busy={busy} error={error} onSubmit={() => void send({ organizationName, name })} footer={toLogin}>
        <TextField label="Your name" required autoComplete="name" value={name} onChange={(e) => setName(e.target.value)} slotProps={{ htmlInput: { maxLength: 200 } }} />
        <TextField label="Business name" required autoFocus autoComplete="organization" value={organizationName} onChange={(e) => setOrganizationName(e.target.value)} slotProps={{ htmlInput: { maxLength: 200 } }} />
      </AuthForm>
    );

  return <LoadingSpinner />;
}
