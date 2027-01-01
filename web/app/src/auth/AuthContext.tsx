import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { api, ApiError, refreshXsrf } from '../api/client';
import type { Me, SetupStatus } from '../api/types';

type AuthState =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'setup'; status: SetupStatus }
  | { kind: 'signedOut' }
  | { kind: 'signedIn'; me: Me };

interface AuthApi {
  state: AuthState;
  login(userName: string, password: string, rememberMe: boolean): Promise<void>;
  setup(fullName: string, userName: string, password: string, setupKey?: string): Promise<void>;
  logout(): Promise<void>;
  reload(): Promise<void>;
}

const AuthContext = createContext<AuthApi | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [state, setState] = useState<AuthState>({ kind: 'loading' });

  const reload = useCallback(async () => {
    try {
      const me = await api<Me>('GET', '/me');
      setState({ kind: 'signedIn', me });
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) {
        try {
          const status = await api<SetupStatus>('GET', '/auth/setup-status');
          setState(status.needsSetup ? { kind: 'setup', status } : { kind: 'signedOut' });
        } catch (inner) {
          setState({ kind: 'error', message: (inner as Error).message });
        }
      } else {
        setState({ kind: 'error', message: (error as Error).message });
      }
    }
  }, []);

  useEffect(() => {
    void reload();
  }, [reload]);

  const value = useMemo<AuthApi>(() => ({
    state,
    reload,
    async login(userName, password, rememberMe) {
      await api('POST', '/auth/login', { userName, password, rememberMe });
      await refreshXsrf(); // the token belongs to the signed-in user now
      await reload();
    },
    async setup(fullName, userName, password, setupKey) {
      await api('POST', '/auth/setup', { fullName, userName, password, setupKey });
      await refreshXsrf();
      await reload();
    },
    async logout() {
      try {
        await api('POST', '/auth/logout');
      } finally {
        await refreshXsrf().catch(() => undefined);
        setState({ kind: 'signedOut' });
      }
    },
  }), [state, reload]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthApi {
  const value = useContext(AuthContext);
  if (!value) throw new Error('useAuth must be used inside AuthProvider');
  return value;
}
