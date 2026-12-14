import { describe, expect, it } from "vitest";
import { formatSouthAfricanDate } from "./dates";

describe("formatSouthAfricanDate", () => {
  it("formats dates using the South African timezone", () => {
    const result = formatSouthAfricanDate("2026-12-15T10:00:00.000Z");

    expect(result).toContain("15 Dec 2026");
    expect(result).toContain("12:00");
  });

  it("converts UTC dates to South African time", () => {
    const result = formatSouthAfricanDate("2026-12-15T00:00:00.000Z");

    expect(result).toContain("15 Dec 2026");
    expect(result).toContain("02:00");
  });
});
