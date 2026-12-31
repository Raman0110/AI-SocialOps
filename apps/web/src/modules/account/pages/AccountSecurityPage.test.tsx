import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { HttpResponse, http } from "msw";
import { describe, expect, it } from "vitest";
import { server } from "../../../test/server";
import { AccountSecurityPage } from "./AccountSecurityPage";

const apiUrl = "http://localhost:8080";

describe("AccountSecurityPage", () => {
  it("turns on two-step verification and shows the recovery codes once", async () => {
    const user = userEvent.setup();
    let mfaEnabled = false;
    server.use(
      http.get(`${apiUrl}/api/account/security`, () =>
        HttpResponse.json({ mfaEnabled, recoveryCodesLeft: mfaEnabled ? 10 : 0, sessions: [] })),
      http.post(`${apiUrl}/api/account/mfa/setup`, () =>
        HttpResponse.json({ secret: "ABCDEFGH", uri: "otpauth://totp/SocialOps:a?secret=ABCDEFGH" })),
      http.post(`${apiUrl}/api/account/mfa/enable`, () => {
        mfaEnabled = true;
        return HttpResponse.json({ recoveryCodes: ["AAAA-BBBB-CCCC-DDDD"] });
      }),
    );
    render(<AccountSecurityPage />);

    await user.click(await screen.findByRole("button", { name: "Turn on" }));
    await user.type(await screen.findByLabelText("Confirm your password"), "password");
    await user.click(screen.getByRole("button", { name: "Continue" }));
    expect(await screen.findByText("ABCDEFGH")).toBeInTheDocument();
    await user.type(screen.getByLabelText("Verification code"), "123456");
    await user.click(screen.getAllByRole("button", { name: "Turn on" }).at(-1)!);

    expect(await screen.findByText("AAAA-BBBB-CCCC-DDDD")).toBeInTheDocument();
    expect(await screen.findByText("10 recovery codes left.")).toBeInTheDocument();
  });
});
