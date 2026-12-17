import { describe, expect, it } from "vitest";
import type { CostCenterDto } from "../../lib/types";
import { parseBudgetPaste } from "./budgetPaste";

const plant = { id: "cc-1", code: "PLANT" } as CostCenterDto;

describe("parseBudgetPaste", () => {
  it("reads an annual amount, with or without a cost centre", () => {
    const { lines, problems } = parseBudgetPaste("6200\t540,000\n6300\tplant\t144000.50", [plant]);
    expect(problems).toEqual([]);
    expect(lines).toEqual([
      { accountCode: "6200", costCenterId: null, annual: 540000 },
      { accountCode: "6300", costCenterId: "cc-1", annual: 144000.5 },
    ]);
  });

  it("reads 12 monthly amounts from Hamle to Sene", () => {
    const months = "10,000\t10,000\t12,000\t12,000\t12,000\t12,000\t12,000\t12,000\t12,000\t12,000\t10,000\t10,000";
    expect(parseBudgetPaste(`6300\tPLANT\t${months}`, [plant]).lines[0]?.months).toHaveLength(12);
  });

  it("gives back a heading, an unknown cost centre and a wrong number of amounts", () => {
    const { lines, problems } = parseBudgetPaste("Account\tAnnual\n6300\tESTATE\t100\n6200\t1\t2", [plant]);
    expect(lines).toEqual([]);
    expect(problems).toHaveLength(3);
  });
});
