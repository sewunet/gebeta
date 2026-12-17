import { useSession } from "../app/context";
import { post } from "./api";

type ItemPrice = { itemId: string; rate?: number | null; priceList?: string | null };

/** The price-list price a customer gets for an item and quantity today (their list, else the default list), or null when no list prices it. */
export function usePriceLookup(customerId?: string | null) {
  const { company } = useSession();
  return async (itemId: string, qty: number): Promise<ItemPrice | null> => {
    if (!company || !itemId) return null;
    try {
      const [p] = await post<ItemPrice[]>("/api/selling/prices", { companyId: company.id, customerId: customerId || null, items: [{ itemId, qty: qty || 1 }] });
      return p?.rate != null ? p : null;
    } catch {
      return null; // no permission or no Selling: the rate is typed by hand
    }
  };
}
