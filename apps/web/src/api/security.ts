import { request } from "./client";

export interface AccountSession {
  id: string;
  isCurrent: boolean;
  createdAt: string;
  lastActiveAt: string;
  ipAddress: string | null;
  userAgent: string | null;
}

export interface AccountSecurity {
  mfaEnabled: boolean;
  recoveryCodesLeft: number;
  sessions: AccountSession[];
}

export interface MfaSetup {
  secret: string;
  uri: string;
}

export interface SecurityEvent {
  sequence: number;
  occurredAt: string;
  eventType: string;
  summary: string;
  userName: string | null;
  ipAddress: string | null;
}

export function getAccountSecurity(): Promise<AccountSecurity> {
  return request({ method: "GET", url: "/api/account/security" });
}

export function changePassword(currentPassword: string, newPassword: string): Promise<void> {
  return request({ method: "POST", url: "/api/account/password", data: { currentPassword, newPassword } });
}

export function beginMfaSetup(password: string): Promise<MfaSetup> {
  return request({ method: "POST", url: "/api/account/mfa/setup", data: { password } });
}

export function enableMfa(code: string): Promise<{ recoveryCodes: string[] }> {
  return request({ method: "POST", url: "/api/account/mfa/enable", data: { code } });
}

export function disableMfa(password: string, code: string): Promise<void> {
  return request({ method: "POST", url: "/api/account/mfa/disable", data: { password, code } });
}

export function revokeSession(sessionId: string): Promise<void> {
  return request({ method: "DELETE", url: `/api/account/sessions/${sessionId}` });
}

export function getSecurityEvents(): Promise<SecurityEvent[]> {
  return request({ method: "GET", url: "/api/security/events" });
}

export function verifySecurityLog(): Promise<{ valid: boolean }> {
  return request({ method: "GET", url: "/api/security/events/verification" });
}
