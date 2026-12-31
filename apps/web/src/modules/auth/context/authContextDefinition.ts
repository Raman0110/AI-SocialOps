import { createContext } from "react";
import type { AuthSession, LoginInput } from "../types/auth";

export interface AuthContextValue {
  session: AuthSession | null;
  /** True until it is known whether the browser still has a session. */
  restoring: boolean;
  login: (input: LoginInput) => Promise<void>;
  logout: () => Promise<void>;
  switchOrganization: (organizationId: string) => Promise<void>;
  createOrganization: (name: string) => Promise<void>;
}

export const AuthContext = createContext<AuthContextValue | null>(null);
