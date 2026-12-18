import type { DishCostDto, RecipeDto } from "../../lib/types";

export type IngredientLine = { key: string; itemId: string; quantity: string; takeawayOnly: boolean };
export const newIngredient = (): IngredientLine => ({ key: crypto.randomUUID(), itemId: "", quantity: "", takeawayOnly: false });

export const linesOf = (recipe?: RecipeDto): IngredientLine[] =>
  recipe?.ingredients.map((i) => ({ key: crypto.randomUUID(), itemId: i.itemId, quantity: String(i.quantity), takeawayOnly: i.takeawayOnly })) ?? [newIngredient()];

/** How a dish stands: a food cost above 35 % of the price is worth a look, above 50 % it hardly earns anything. */
export function costState(dish: DishCostDto): { key: string; tone: "positive" | "critical" | "negative" | "neutral" } {
  if (!dish.hasRecipe && !dish.isBought) return { key: "rest.noRecipe", tone: "critical" };
  if (dish.cost == null) return { key: "rest.costUnknown", tone: "critical" };
  if (dish.foodCostPercent == null) return { key: "rest.forOthers", tone: "neutral" };
  return dish.foodCostPercent > 50 ? { key: "rest.costHigh", tone: "negative" } : dish.foodCostPercent > 35 ? { key: "rest.costWatch", tone: "critical" } : { key: "rest.costGood", tone: "positive" };
}
