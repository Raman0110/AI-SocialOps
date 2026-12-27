import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { HttpResponse, http } from "msw";
import { describe, expect, it } from "vitest";
import { server } from "../../../test/server";
import { apiInboxReadDataSource } from "../services/inboxReadDataSource";
import { setStoredSession } from "../../auth/services/authStorage";
import { InboxPage } from "./InboxPage";

const apiUrl = "http://localhost:8080";
const pageOf = (items: unknown[]) => ({ items, total: items.length, page: 1, pageSize: 25 });
const organizationId = "00000000-0000-0000-0000-000000000001";
const conversationId = "10000000-0000-0000-0000-000000000001";

describe("InboxPage API integration", () => {
  it("loads the inbox and selected conversation through HTTP", async () => {
    setStoredSession({
      accessToken: "test-token",
      expiresAtUtc: "2099-01-01T00:00:00Z",
      user: { id: "user-1", name: "Test Owner", email: "owner@example.com" },
      organization: { id: organizationId, name: "UrbanThreads", role: "Owner" },
      memberships: [{ id: organizationId, name: "UrbanThreads", role: "Owner" }],
    });
    server.use(
      http.get(`${apiUrl}/api/conversations`, ({ request }) => {
        const url = new URL(request.url);

        expect(url.searchParams.get("organizationId")).toBe(organizationId);
        expect(request.headers.get("Authorization")).toBe("Bearer test-token");

        return HttpResponse.json(pageOf([
          {
            id: conversationId,
            customerName: "API Customer",
            platform: "Instagram",
            username: "api.customer",
            socialAccountName: "UrbanThreads Instagram",
            status: "Open",
            lastMessage: "Loaded from the backend contract",
            lastMessageAt: "2026-10-27T08:30:00Z",
          },
        ]));
      }),
      http.get(`${apiUrl}/api/conversations/tags`, () => HttpResponse.json([])),
      http.get(`${apiUrl}/api/conversations/${conversationId}`, () =>
        HttpResponse.json({
          id: conversationId,
          organizationId,
          customerName: "API Customer",
          platform: "Instagram",
          username: "api.customer",
          socialAccountName: "UrbanThreads Instagram",
          status: "Open",
          messages: [
            {
              id: "20000000-0000-0000-0000-000000000001",
              direction: "Inbound",
              senderType: "Customer",
              content: "API inbound message",
              sentAt: "2026-10-27T08:30:00Z",
            },
          ],
        }),
      ),
      http.get(`${apiUrl}/api/agent-actions`, () => HttpResponse.json([])),
    );

    renderInbox();

    expect(await screen.findByText("API Customer")).toBeInTheDocument();
    expect(screen.getByText("Live API")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: /api customer/i }));

    expect(await screen.findByText("API inbound message")).toBeInTheDocument();
    expect(screen.getByText("Customer")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /generate ai reply/i })).toBeEnabled();
  });

  it("asks the server for filtered pages", async () => {
    const queries: URLSearchParams[] = [];
    server.use(
      http.get(`${apiUrl}/api/conversations/tags`, () => HttpResponse.json([])),
      http.get(`${apiUrl}/api/conversations`, ({ request }) => {
        const params = new URL(request.url).searchParams;
        queries.push(params);
        return HttpResponse.json({
          items: [{
            id: conversationId,
            customerName: `Customer on page ${params.get("page")}`,
            platform: "Instagram",
            username: "api.customer",
            socialAccountName: "UrbanThreads Instagram",
            status: "Open",
            lastMessage: "Hello",
            lastMessageAt: "2026-10-27T08:30:00Z",
          }],
          total: 60,
          page: Number(params.get("page")),
          pageSize: 25,
        });
      }),
    );

    renderInbox();
    expect(await screen.findByText("Customer on page 1")).toBeInTheDocument();

    fireEvent.click(screen.getByTitle("2"));
    expect(await screen.findByText("Customer on page 2")).toBeInTheDocument();

    fireEvent.change(screen.getByPlaceholderText("Search conversations"), { target: { value: "refund" } });

    await waitFor(() => expect(queries.at(-1)?.get("search")).toBe("refund"));
    expect(queries.at(-1)?.get("page")).toBe("1");
  }, 30_000);

  it("renders the empty state for an empty API inbox", async () => {
    server.use(
      http.get(`${apiUrl}/api/conversations`, () => HttpResponse.json(pageOf([]))),
      http.get(`${apiUrl}/api/conversations/tags`, () => HttpResponse.json([])),
    );

    renderInbox();

    expect(await screen.findByText("No conversations yet.")).toBeInTheDocument();
    expect(screen.getByText("0 of 0 conversations")).toBeInTheDocument();
  });

  it("shows an authentication error for a 401 response", async () => {
    server.use(
      http.get(`${apiUrl}/api/conversations`, () =>
        HttpResponse.json({ title: "Unauthorized" }, { status: 401 }),
      ),
    );

    renderInbox();

    expect(
      await screen.findByText("Your session has expired. Sign in again."),
    ).toBeInTheDocument();
  });

  it("shows a service error for a server failure", async () => {
    server.use(
      http.get(`${apiUrl}/api/conversations`, () =>
        HttpResponse.json({ title: "Unexpected failure" }, { status: 500 }),
      ),
    );

    renderInbox();

    expect(
      await screen.findByText("The inbox service is temporarily unavailable."),
    ).toBeInTheDocument();
  });
});

function renderInbox() {
  render(
    <InboxPage
      organizationId={organizationId}
      dataSource={apiInboxReadDataSource}
    />,
  );
}
