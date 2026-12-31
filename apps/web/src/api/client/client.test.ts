import { HttpResponse, http } from "msw";
import { describe, expect, it } from "vitest";
import { getAccessToken, getStoredSession, setStoredSession } from "../../modules/auth/services/authStorage";
import type { AuthSession } from "../../modules/auth/types/auth";
import { server } from "../../test/server";
import { refreshSession, request } from "./client";

const apiUrl = "http://localhost:8080";
const session = (accessToken: string): AuthSession => ({
  accessToken,
  expiresAtUtc: "2099-01-01T00:00:00Z",
  user: { id: "user-1", name: "Owner", email: "owner@example.com" },
  organization: { id: "org-1", name: "Org", role: "Owner" },
  memberships: [],
});

describe("session handling", () => {
  it("replaces an expired token once for all waiting requests and repeats them", async () => {
    let refreshes = 0;
    setStoredSession(session("old"));
    server.use(
      http.post(`${apiUrl}/api/auth/refresh`, ({ request: refresh }) => {
        refreshes += 1;
        // The tab asks for its own workspace, whatever other tabs switched to.
        expect(new URL(refresh.url).searchParams.get("organizationId")).toBe("org-1");
        return HttpResponse.json(session("new"));
      }),
      http.get(`${apiUrl}/api/data`, ({ request: data }) =>
        data.headers.get("Authorization") === "Bearer new"
          ? HttpResponse.json("ok")
          : new HttpResponse(null, { status: 401 })),
    );

    const results = await Promise.all([1, 2, 3].map(() => request({ url: "/api/data" })));

    expect(results).toEqual(["ok", "ok", "ok"]);
    expect(refreshes).toBe(1);
  });

  it("signs out when the session was ended, without looping", async () => {
    let calls = 0;
    setStoredSession(session("old"));
    server.use(
      http.post(`${apiUrl}/api/auth/refresh`, () => new HttpResponse(null, { status: 401 })),
      http.get(`${apiUrl}/api/data`, () => { calls += 1; return new HttpResponse(null, { status: 401 }); }),
    );

    await expect(request({ url: "/api/data" })).rejects.toMatchObject({ status: 401 });

    expect(calls).toBe(1);
    expect(getStoredSession()).toBeNull();
  });

  it("stays signed in when the refresh fails only because the network is down", async () => {
    setStoredSession(session("old"));
    server.use(http.post(`${apiUrl}/api/auth/refresh`, () => HttpResponse.error()));

    expect(await refreshSession()).toBeNull();

    expect(getAccessToken()).toBe("old");
  });

  it("never writes the token to browser storage", () => {
    setStoredSession(session("secret-token"));

    expect(JSON.stringify({ ...window.localStorage, ...window.sessionStorage })).not.toContain("secret-token");
  });
});
