import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { ApiError } from "../../../api/client";
import { LoginPage } from "./LoginPage";

describe("LoginPage", () => {
  it("submits email and password", async () => {
    const user = userEvent.setup();
    const onLogin = vi.fn().mockResolvedValue(undefined);
    render(<LoginPage onLogin={onLogin} />);

    await user.type(screen.getByLabelText("Email"), "owner@example.com");
    await user.type(screen.getByLabelText("Password"), "password123");
    await user.click(screen.getByRole("button", { name: "Sign in" }));

    expect(onLogin).toHaveBeenCalledWith({
      email: "owner@example.com",
      password: "password123",
    });
  });

  it("asks for a code only after the password is accepted, and keeps asking when it is wrong", async () => {
    const user = userEvent.setup();
    const failure = (code: string) => new ApiError("Sign-in failed", { status: 401, details: { code } });
    const onLogin = vi.fn()
      .mockRejectedValueOnce(failure("mfa_required"))
      .mockRejectedValueOnce(failure("mfa_invalid"))
      .mockResolvedValueOnce(undefined);
    render(<LoginPage onLogin={onLogin} />);
    expect(screen.queryByLabelText("Verification code")).not.toBeInTheDocument();

    await user.type(screen.getByLabelText("Email"), "owner@example.com");
    await user.type(screen.getByLabelText("Password"), "password123");
    await user.click(screen.getByRole("button", { name: "Sign in" }));
    await user.type(await screen.findByLabelText("Verification code"), "111111");
    await user.click(screen.getByRole("button", { name: "Verify" }));

    expect(await screen.findByText("The code is incorrect or was already used.")).toBeInTheDocument();
    await user.clear(screen.getByLabelText("Verification code"));
    await user.type(screen.getByLabelText("Verification code"), "222222");
    await user.click(screen.getByRole("button", { name: "Verify" }));
    expect(onLogin).toHaveBeenLastCalledWith({
      email: "owner@example.com",
      password: "password123",
      code: "222222",
    });
  });
});
