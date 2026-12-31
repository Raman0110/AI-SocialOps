import type { AuthSession } from "../types/auth";

// The access token lives in memory only: nothing readable is left in the browser for injected
// scripts or shared computers. Reloading restores the session from the HttpOnly refresh cookie.
let session: AuthSession | null = null;
const listeners = new Set<() => void>();

export function getStoredSession(): AuthSession | null {
  return session;
}

export function setStoredSession(next: AuthSession | null): void {
  session = next;
  listeners.forEach((listener) => listener());
}

export function clearStoredSession(): void {
  setStoredSession(null);
}

export function getAccessToken(): string | null {
  return session?.accessToken ?? null;
}

export function subscribeToSession(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

// Earlier versions kept the token here.
try {
  window.localStorage.removeItem("socialops.auth.session");
} catch {
  // Storage is blocked, so there is nothing to remove.
}
