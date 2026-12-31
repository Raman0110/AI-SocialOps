import { useEffect, useMemo, useState, useSyncExternalStore } from "react";
import type { ReactNode } from "react";
import {
  createOrganization as createOrganizationRequest,
  login as loginRequest,
  logout as logoutRequest,
  switchOrganization as switchOrganizationRequest,
} from "../../../api/auth";
import { refreshSession } from "../../../api/client";
import {
  clearStoredSession,
  getStoredSession,
  setStoredSession,
  subscribeToSession,
} from "../services/authStorage";
import { AuthContext, type AuthContextValue } from "./authContextDefinition";

export function AuthProvider({ children }: { children: ReactNode }) {
  const session = useSyncExternalStore(subscribeToSession, getStoredSession);
  const [restoring, setRestoring] = useState(true);

  useEffect(() => {
    // After a reload the refresh cookie is all that is left of the session.
    void refreshSession().finally(() => setRestoring(false));
  }, []);

  const value = useMemo<AuthContextValue>(() => ({
    session,
    restoring,
    login: async (input) => setStoredSession(await loginRequest(input)),
    logout: async () => {
      try {
        await logoutRequest();
      } catch {
        // Offline: this browser still forgets the access token below.
      } finally {
        clearStoredSession();
      }
    },
    switchOrganization: async (organizationId) =>
      setStoredSession(await switchOrganizationRequest(organizationId)),
    createOrganization: async (name) => setStoredSession(await createOrganizationRequest(name)),
  }), [session, restoring]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
