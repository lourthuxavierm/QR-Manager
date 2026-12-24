import { useMutation } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import type { SessionResponse, SignInResponse } from '../../core/api';
import { startSession } from '../../core/auth/session';

export type Challenge = NonNullable<SignInResponse['twoStep']>;

/** A first sign-in step. It ends in a session, or in a challenge to show the code form for. */
export function useSignIn(send: () => Promise<SignInResponse>, next = '/') {
  const router = useRouter();
  // In memory only: after a reload the person starts again.
  const [challenge, setChallenge] = useState<Challenge | null>(null);
  const finish = (session: SessionResponse) => { startSession(session); router.replace(next); };
  const mutation = useMutation({
    mutationFn: send,
    onSuccess: ({ accessToken, user, twoStep }) => {
      if (twoStep) setChallenge(twoStep);
      else if (accessToken && user) finish({ accessToken, user });
    },
  });
  return { ...mutation, challenge, finish, restart: () => setChallenge(null) };
}
