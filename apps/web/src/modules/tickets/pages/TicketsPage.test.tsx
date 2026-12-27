import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import type { TicketDataSource } from "../services/ticketDataSource";
import type { Ticket } from "../types/tickets";
import { TicketsPage } from "./TicketsPage";

const ticket: Ticket = {
  id: "ticket-1",
  conversationId: "conversation-1",
  customerName: "Maya Sharma",
  title: "Damaged parcel",
  description: "The box arrived crushed.",
  priority: "High",
  status: "Open",
  assignedToUserId: null,
  assignedToName: null,
  createdAt: "2026-10-08T09:25:00Z",
};

function createDataSource(): TicketDataSource {
  return {
    getTickets: vi.fn().mockResolvedValue({ items: [ticket], total: 1, page: 1, pageSize: 25 }),
    getMembers: vi.fn().mockResolvedValue([{ userId: "user-1", name: "Asha Rai", role: "Agent" }]),
    updateStatus: vi.fn().mockResolvedValue(ticket),
    assign: vi.fn().mockResolvedValue(ticket),
  };
}

describe("TicketsPage", () => {
  it("lists tickets and links to the conversation", async () => {
    const user = userEvent.setup();
    const onOpenConversation = vi.fn();
    render(<TicketsPage canEdit onOpenConversation={onOpenConversation} dataSource={createDataSource()} />);

    expect(await screen.findByText("Damaged parcel")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Open chat" }));

    expect(onOpenConversation).toHaveBeenCalledWith("conversation-1");
  });

  it("changes the status and assignee", async () => {
    const user = userEvent.setup();
    const dataSource = createDataSource();
    render(<TicketsPage canEdit onOpenConversation={vi.fn()} dataSource={dataSource} />);

    await user.click(await screen.findByRole("combobox", { name: "Status of Damaged parcel" }));
    await user.click(await screen.findByTitle("Resolved"));
    await waitFor(() => expect(dataSource.updateStatus).toHaveBeenCalledWith("ticket-1", "Resolved"));

    await user.click(screen.getByRole("combobox", { name: "Assignee of Damaged parcel" }));
    await user.click(await screen.findByTitle("Asha Rai"));
    await waitFor(() => expect(dataSource.assign).toHaveBeenCalledWith("ticket-1", "user-1"));
  });

  it("is read only for viewers", async () => {
    render(<TicketsPage canEdit={false} onOpenConversation={vi.fn()} dataSource={createDataSource()} />);

    expect(await screen.findByRole("combobox", { name: "Status of Damaged parcel" })).toBeDisabled();
    expect(screen.getByRole("combobox", { name: "Assignee of Damaged parcel" })).toBeDisabled();
  });
});
