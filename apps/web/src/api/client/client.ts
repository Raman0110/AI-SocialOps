import axios from "axios";
import type {
  AxiosInstance,
  AxiosRequestConfig,
  InternalAxiosRequestConfig,
} from "axios";
import { ApiError, getErrorMessage } from "./utils/api-client.utils";
import { clearStoredSession, getAccessToken, getStoredSession, setStoredSession } from "../../modules/auth/services/authStorage";
import type { AuthSession } from "../../modules/auth/types/auth";

const DEFAULT_API_URL = "http://localhost:8080";
const DEFAULT_TIMEOUT_MS = 15_000;

const apiBaseUrl = import.meta.env.VITE_API_URL?.trim() || DEFAULT_API_URL;

// These decide whether there is a session, so a 401 from them is an answer, not an expired token.
const SESSION_URLS = ["/api/auth/login", "/api/auth/refresh", "/api/auth/logout"];

function createApiClient(): AxiosInstance {
  const client = axios.create({
    baseURL: apiBaseUrl,
    headers: {
      Accept: "application/json",
      "Content-Type": "application/json",
    },
    timeout: DEFAULT_TIMEOUT_MS,
  });

  client.interceptors.request.use((config) => {
    const accessToken = getAccessToken();

    if (accessToken) {
      config.headers.Authorization = `Bearer ${accessToken}`;
    }

    // Only these endpoints read or set the refresh cookie.
    config.withCredentials = config.url?.startsWith("/api/auth/") ?? false;

    return config;
  });

  client.interceptors.response.use(
    (response) => response,
    async (error: unknown) => {
      if (!axios.isAxiosError(error)) {
        return Promise.reject(error);
      }

      const config = error.config as RetryableConfig | undefined;

      if (error.response?.status === 401 && config && !config.retried &&
          getStoredSession() && !SESSION_URLS.some((url) => config.url?.startsWith(url))) {
        // Access tokens are short-lived; get a new one and repeat the request once.
        if (await refreshSession()) {
          return client.request({ ...config, retried: true } as RetryableConfig);
        }
      }

      return Promise.reject(
        new ApiError(getErrorMessage(error), {
          status: error.response?.status,
          details: error.response?.data,
          cause: error,
        })
      );
    }
  );

  return client;
}

export const apiClient = createApiClient();

type RetryableConfig = InternalAxiosRequestConfig & { retried?: boolean };

let refreshing: Promise<AuthSession | null> | null = null;

/** Resolves to null when the user has to sign in again. Simultaneous callers share one request. */
export function refreshSession(): Promise<AuthSession | null> {
  refreshing ??= requestNewSession().finally(() => { refreshing = null; });
  return refreshing;
}

async function requestNewSession(): Promise<AuthSession | null> {
  const before = getStoredSession();

  try {
    const next = await request<AuthSession>({
      method: "POST",
      url: "/api/auth/refresh",
      params: { organizationId: before?.organization.id },
    });
    // Signing out or switching workspace while this was running wins.
    if (getStoredSession() !== before) return getStoredSession();
    setStoredSession(next);
    return next;
  } catch (error) {
    // Being offline or briefly rate limited is not being signed out.
    if (error instanceof ApiError && error.status === 401 && getStoredSession() === before) clearStoredSession();
    return null;
  }
}

export async function request<TResponse>(config: AxiosRequestConfig): Promise<TResponse> {
  const response = await apiClient.request<TResponse>(config);

  return response.data;
}
