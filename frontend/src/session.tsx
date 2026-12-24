import { createContext, useContext } from 'react';

export type Me = {
  id: number; name: string; email: string; language: 'en' | 'fr'; is_platform_admin: boolean;
  mfa_enabled: boolean; mfa_setup_required: boolean; must_reset: boolean;
  permissions: Record<string, string[]>; csrf_token: string;
  organization: { id: number; name: string; is_demo: boolean } | null;
};

export const Session = createContext<Me | null>(null);

export function useSession() {
  const me = useContext(Session)!;
  return { me, can: (feature: string, action = 'read') => me.permissions[feature]?.includes(action) ?? false };
}
