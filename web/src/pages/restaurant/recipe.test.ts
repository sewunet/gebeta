import { describe, expect, it } from "vitest";
import type { DishCostDto } from "../../lib/types";
import { costState, linesOf } from "./recipe";

const dish = (patch: Partial<DishCostDto>): DishCostDto => ({ itemId: "1", name: "Shiro", menu: "Main", section: "Wot", price: 200, hasRecipe: true, isBought: false, cost: 50, foodCostPercent: 25, missingCosts: [], ...patch });

describe("recipes", () => {
  it("says how a dish stands", () => {
    expect(costState(dish({})).key).toBe("rest.costGood");
    expect(costState(dish({ foodCostPercent: 35.1 })).key).toBe("rest.costWatch");
    expect(costState(dish({ foodCostPercent: 51 })).tone).toBe("negative");
    expect(costState(dish({ hasRecipe: false, cost: undefined, foodCostPercent: undefined })).key).toBe("rest.noRecipe");
    expect(costState(dish({ cost: undefined, foodCostPercent: undefined })).key).toBe("rest.costUnknown");
    expect(costState(dish({ hasRecipe: false, isBought: true, foodCostPercent: 40 })).key).toBe("rest.costWatch");
    expect(costState(dish({ menu: undefined, price: undefined, foodCostPercent: undefined })).key).toBe("rest.forOthers");
  });
  it("starts a new recipe with one empty line", () => {
    expect(linesOf()).toHaveLength(1);
    expect(linesOf({ itemId: "1", itemCode: "a", itemName: "a", uom: "kg", yield: 10, ingredients: [{ itemId: "2", itemCode: "b", itemName: "b", uom: "kg", quantity: 1.5, takeawayOnly: true }] })[0])
      .toMatchObject({ itemId: "2", quantity: "1.5", takeawayOnly: true });
  });
});
