using Gebeta.SharedKernel;

namespace Gebeta.Stock.Domain.Ledger;

/// <summary>Where a serial number is now.</summary>
public enum SerialState
{
    /// <summary>In one of our warehouses.</summary>
    InStock,

    /// <summary>Delivered to a customer; its warranty runs from the delivery.</summary>
    Delivered,

    /// <summary>Issued for our own use: production, the kitchen or a department.</summary>
    Consumed,

    /// <summary>Written off, returned to the supplier, or not found at a stock count.</summary>
    Removed,
}

/// <summary>
/// One unit of an item kept by serial number. It comes into stock on a receipt (or is found at a count), moves between warehouses, and leaves to a customer,
/// to our own use, or is written off. Stock of the item that no serial number holds is "no serial" (stock there before serial numbers were turned on).
/// </summary>
public sealed class SerialNo : Entity
{
    private SerialNo()
    {
        Number = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public Guid ItemId { get; private set; }
    public string Number { get; private set; }
    public SerialState State { get; private set; }

    /// <summary>The warehouse it is in, while in stock.</summary>
    public Guid? WarehouseId { get; private set; }

    /// <summary>The supplier it came from (while in stock) or the customer it was delivered to (once delivered).</summary>
    public Guid? PartyId { get; private set; }

    public string? PartyName { get; private set; }

    /// <summary>The day it first came into stock.</summary>
    public DateOnly ReceivedOn { get; private set; }

    public DateOnly? DeliveredOn { get; private set; }

    /// <summary>The last day of the warranty, counted from the delivery.</summary>
    public DateOnly? WarrantyUntil { get; private set; }

    /// <summary>The receipt, production or count that first brought it in.</summary>
    public string? Source { get; private set; }

    public bool UnderWarranty(DateOnly on) => State == SerialState.Delivered && WarrantyUntil is { } w && on <= w;

    public static string? CheckNumber(string? number) =>
        (number ?? string.Empty).Trim() is { Length: >= 1 and <= 60 } n && !n.Any(char.IsControl) ? null : "A serial number is 1 to 60 characters.";

    public static SerialNo Create(Guid companyId, Guid itemId, string number, DateOnly receivedOn, (Guid Id, string Name)? supplier, string? source)
    {
        if (CheckNumber(number) is { } wrong)
        {
            throw new DomainException("stock.serial_number", wrong);
        }

        return new SerialNo
        {
            CompanyId = companyId, ItemId = itemId, Number = number.Trim(), State = SerialState.Removed, ReceivedOn = receivedOn, PartyId = supplier?.Id,
            PartyName = supplier?.Name, Source = source,
        };
    }

    internal SerialSnapshot Snapshot() => new(State, WarehouseId, PartyId, PartyName, DeliveredOn, WarrantyUntil);

    internal void Restore(SerialSnapshot s) => (State, WarehouseId, PartyId, PartyName, DeliveredOn, WarrantyUntil) = (s.State, s.WarehouseId, s.PartyId, s.PartyName, s.DeliveredOn, s.WarrantyUntil);

    internal void IntoStock(Guid warehouseId, DateOnly date)
    {
        if (State == SerialState.Delivered)
        {
            // Back from the customer: no longer theirs, and no warranty running.
            (PartyId, PartyName, DeliveredOn, WarrantyUntil) = (null, null, null, null);
        }

        (State, WarehouseId) = (SerialState.InStock, warehouseId);
        if (date < ReceivedOn)
        {
            ReceivedOn = date;
        }
    }

    internal void Deliver(Guid customerId, string customerName, DateOnly date, int? warrantyDays) =>
        (State, WarehouseId, PartyId, PartyName, DeliveredOn, WarrantyUntil) =
        (SerialState.Delivered, null, customerId, customerName, date, warrantyDays is { } days ? date.AddDays(days) : null);

    internal void Leave(SerialState state) => (State, WarehouseId) = (state, null);
}

/// <summary>A serial number as it was before a movement, put back when the stock entry is cancelled.</summary>
public sealed record SerialSnapshot(SerialState State, Guid? WarehouseId, Guid? PartyId, string? PartyName, DateOnly? DeliveredOn, DateOnly? WarrantyUntil);

/// <summary>
/// One movement of one serial number, written with the stock entry that moved it and cancelled with it. It keeps the serial number as it was before, so a
/// cancellation puts it back, and as it was after, so a cancellation is refused once the serial number has moved again.
/// </summary>
public sealed class SerialMovement : Entity
{
    private SerialMovement()
    {
    }

    public Guid CompanyId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid SerialId { get; private set; }
    public Guid VoucherId { get; private set; }
    public int LineIndex { get; private set; }
    public DateOnly PostingDate { get; private set; }
    public Guid? FromWarehouseId { get; private set; }
    public Guid? ToWarehouseId { get; private set; }

    /// <summary>The serial number was first made by this movement; cancelling removes it.</summary>
    public bool IsNew { get; private set; }

    public SerialState StateBefore { get; private set; }
    public Guid? PartyIdBefore { get; private set; }
    public string? PartyNameBefore { get; private set; }
    public DateOnly? DeliveredOnBefore { get; private set; }
    public DateOnly? WarrantyUntilBefore { get; private set; }
    public SerialState StateAfter { get; private set; }
    public bool IsCancelled { get; private set; }

    internal static SerialMovement Create(StockEntry entry, int line, SerialNo serial, SerialSnapshot before, bool isNew) => new()
    {
        CompanyId = entry.CompanyId, ItemId = serial.ItemId, SerialId = serial.Id, VoucherId = entry.Id, LineIndex = line, PostingDate = entry.PostingDate,
        FromWarehouseId = before.WarehouseId, ToWarehouseId = serial.WarehouseId, IsNew = isNew, StateBefore = before.State, PartyIdBefore = before.PartyId,
        PartyNameBefore = before.PartyName, DeliveredOnBefore = before.DeliveredOn, WarrantyUntilBefore = before.WarrantyUntil, StateAfter = serial.State,
    };

    /// <summary>Whether the serial number is still where this movement left it (nothing has moved it since).</summary>
    public bool StillHolds(SerialNo serial)
    {
        ArgumentNullException.ThrowIfNull(serial);
        return serial.State == StateAfter && serial.WarehouseId == ToWarehouseId;
    }

    /// <summary>Puts the serial number back as it was before this movement.</summary>
    public void Undo(SerialNo serial)
    {
        ArgumentNullException.ThrowIfNull(serial);
        serial.Restore(new SerialSnapshot(StateBefore, FromWarehouseId, PartyIdBefore, PartyNameBefore, DeliveredOnBefore, WarrantyUntilBefore));
        IsCancelled = true;
    }
}

/// <summary>Item settings serial numbers need.</summary>
public sealed record SerialItem(bool TracksSerials, int? WarrantyDays);

/// <summary>The serial numbers a stock entry made and moved, decided when it is submitted.</summary>
public sealed record SerialPostingResult(IReadOnlyList<SerialNo> NewSerials, IReadOnlyList<SerialMovement> Movements);

/// <summary>
/// Decides the serial numbers of each line of a stock entry of items kept by serial number. Quantities are whole units. Receipts name every unit (production
/// numbers them after the work order); a customer's return names those it sends back. Deliveries to a customer and returns to the supplier name the serial
/// numbers that go, past any "no serial" stock; other issues and transfers take "no serial" stock first and then the serial numbers received first. A stock count
/// lists the serial numbers found: those not found are removed. Values are not touched.
/// </summary>
public static class SerialPosting
{
    /// <param name="known">Every serial number the entry names and every one in stock in the warehouses it takes from, by item and number (tracked).</param>
    /// <param name="stockQty">The quantity of each item in each warehouse the entry touches, before it (from the stock ledger).</param>
    public static SerialPostingResult Post(StockEntry entry, IReadOnlyDictionary<Guid, SerialItem> items, IReadOnlyCollection<SerialNo> known,
        IReadOnlyDictionary<(Guid Item, Guid Warehouse), decimal> stockQty)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(stockQty);
        var date = entry.PostingDate;
        var serials = new Dictionary<(Guid, string), SerialNo>(new NumberComparer());
        foreach (var s in known)
        {
            serials[(s.ItemId, s.Number)] = s;
        }

        var fresh = new List<SerialNo>();
        var moves = new List<SerialMovement>();
        // What no serial number holds in each warehouse, taken before any line moves a serial number.
        var noSerial = new Dictionary<(Guid, Guid), decimal>();
        foreach (var l in entry.Lines.Where(l => items.GetValueOrDefault(l.ItemId)?.TracksSerials == true))
        {
            foreach (var w in new[] { l.SourceWarehouseId, l.TargetWarehouseId }.OfType<Guid>().Where(w => !noSerial.ContainsKey((l.ItemId, w))))
            {
                noSerial[(l.ItemId, w)] = stockQty.GetValueOrDefault((l.ItemId, w)) - known.Count(s => s.ItemId == l.ItemId && s.State == SerialState.InStock && s.WarehouseId == w);
            }
        }

        decimal NoSerial(Guid item, Guid warehouse) => noSerial.GetValueOrDefault((item, warehouse));

        void Move(int line, SerialNo serial, bool isNew, Action change)
        {
            var before = serial.Snapshot();
            change();
            moves.Add(SerialMovement.Create(entry, line, serial, before, isNew));
        }

        SerialNo New(StockEntryLine l, string number)
        {
            var supplier = entry.Purpose == StockEntryPurpose.Receipt && !entry.IsReturn && entry.PartyId is { } p ? (p, entry.PartyName ?? string.Empty) : ((Guid, string)?)null;
            var serial = SerialNo.Create(entry.CompanyId, l.ItemId, number, date, supplier, entry.Name);
            serials[(l.ItemId, serial.Number)] = serial;
            fresh.Add(serial);
            return serial;
        }

        var lines = entry.Lines.ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            if (!items.TryGetValue(l.ItemId, out var settings) || !settings.TracksSerials)
            {
                if (l.Serials is { Count: > 0 })
                {
                    throw new DomainException("stock.serial_item", $"{l.ItemCode} has no serial numbers.");
                }

                continue;
            }

            if (l.Qty != decimal.Truncate(l.Qty))
            {
                throw new DomainException("stock.serial_whole", $"{l.ItemCode} has serial numbers, so it is counted in whole units, not {BatchPosting.Q(l.Qty)}.");
            }

            var given = (l.Serials ?? []).Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
            if (given.FirstOrDefault(n => SerialNo.CheckNumber(n) is not null) is { } bad)
            {
                throw new DomainException("stock.serial_number", $"{l.ItemCode}: {SerialNo.CheckNumber(bad)}");
            }

            var earlier = lines.Take(i).Where(o => o.ItemId == l.ItemId).SelectMany(o => o.Serials ?? []).ToList();
            if (given.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key)
                    .Concat(given.Where(n => earlier.Contains(n, StringComparer.OrdinalIgnoreCase))).FirstOrDefault() is { } twice)
            {
                throw new DomainException("stock.serial_twice", $"{l.ItemCode}: serial number {twice} is given twice.");
            }

            if (given.Count > l.Qty)
            {
                throw new DomainException("stock.serial_count", $"{l.ItemCode}: {given.Count} serial numbers are given for {BatchPosting.Q(l.Qty)} {l.Uom}.");
            }

            SerialNo? Find(string number) => serials.GetValueOrDefault((l.ItemId, number));
            string Where(SerialNo s) => s.State switch
            {
                SerialState.InStock => "is in stock in another warehouse",
                SerialState.Delivered => $"was delivered to {s.PartyName}",
                SerialState.Consumed => "was issued for our own use",
                _ => "is no longer in stock",
            };

            var decided = new List<string>();
            if (entry.Purpose == StockEntryPurpose.Receipt && !entry.IsReturn)
            {
                var into = l.TargetWarehouseId!.Value;
                if (given.Count == 0 && entry.BatchFromReference && entry.Reference is { } reference)
                {
                    // Production numbers what it makes after the work order: WO-0001-001, -002 and on, past numbers already used.
                    for (var k = 1; given.Count < l.Qty; k++)
                    {
                        var number = $"{reference}-{k:000}";
                        if (Find(number) is null && !given.Contains(number, StringComparer.OrdinalIgnoreCase))
                        {
                            given.Add(number);
                        }
                    }
                }

                if (given.Count != l.Qty)
                {
                    throw new DomainException("stock.serial_receipt", $"{l.ItemCode} has serial numbers: give the serial number of each of the {BatchPosting.Q(l.Qty)} received ({given.Count} given).");
                }

                foreach (var number in given)
                {
                    var serial = Find(number);
                    if (serial is { State: SerialState.InStock })
                    {
                        throw new DomainException("stock.serial_in_stock", $"{l.ItemCode}: serial number {serial.Number} is already in stock.");
                    }

                    var isNew = serial is null;
                    serial ??= New(l, number);
                    Move(i, serial, isNew, () => serial.IntoStock(into, date));
                    decided.Add(serial.Number);
                }
            }
            else if (entry.Purpose == StockEntryPurpose.Receipt)
            {
                // A customer's return: the serial numbers it sends back, if known; the rest comes back without one.
                var into = l.TargetWarehouseId!.Value;
                foreach (var number in given)
                {
                    var serial = Find(number);
                    if (serial is not { State: SerialState.Delivered } || serial.PartyId != entry.PartyId)
                    {
                        throw new DomainException("stock.serial_return", serial is null
                            ? $"{l.ItemCode}: there is no serial number {number}."
                            : $"{l.ItemCode}: serial number {serial.Number} {(serial.State == SerialState.Delivered ? $"was delivered to {serial.PartyName}, not {entry.PartyName}" : Where(serial))}.");
                    }

                    Move(i, serial, false, () => serial.IntoStock(into, date));
                    decided.Add(serial.Number);
                }
            }
            else if (entry.Purpose == StockEntryPurpose.Reconciliation)
            {
                var at = l.TargetWarehouseId!.Value;
                var here = serials.Values.Where(s => s.ItemId == l.ItemId && s.State == SerialState.InStock && s.WarehouseId == at).ToList();
                if (given.Count == 0 && here.Count == 0)
                {
                    continue; // nothing here has a serial number yet
                }

                if (given.Count != l.Qty)
                {
                    throw new DomainException("stock.serial_count", $"{l.ItemCode} has serial numbers: list the serial number of each of the {BatchPosting.Q(l.Qty)} counted ({given.Count} listed).");
                }

                foreach (var number in given)
                {
                    var serial = Find(number);
                    if (serial is { State: SerialState.InStock } && serial.WarehouseId != at)
                    {
                        throw new DomainException("stock.serial_elsewhere", $"{l.ItemCode}: serial number {serial.Number} is in stock in another warehouse; transfer it first.");
                    }

                    if (serial is { State: SerialState.InStock })
                    {
                        decided.Add(serial.Number);
                        continue;
                    }

                    var isNew = serial is null;
                    serial ??= New(l, number);
                    Move(i, serial, isNew, () => serial.IntoStock(at, date));
                    decided.Add(serial.Number);
                }

                foreach (var missing in here.Where(s => !decided.Contains(s.Number, StringComparer.OrdinalIgnoreCase)))
                {
                    Move(i, missing, false, () => missing.Leave(SerialState.Removed));
                }

                noSerial[(l.ItemId, at)] = 0m;
            }
            else
            {
                var from = l.SourceWarehouseId!.Value;
                var toCustomer = entry.Purpose == StockEntryPurpose.Issue && entry.PartyId is not null && !entry.IsReturn;
                var named = (entry.IsReturn || toCustomer) && entry.PartyId is not null;
                var taken = new List<SerialNo>();
                foreach (var number in given)
                {
                    var serial = Find(number);
                    if (serial is not { State: SerialState.InStock } || serial.WarehouseId != from || taken.Contains(serial))
                    {
                        throw new DomainException("stock.serial_missing", serial is null
                            ? $"{l.ItemCode}: there is no serial number {number}."
                            : $"{l.ItemCode}: serial number {serial.Number} {(serial.State == SerialState.InStock ? "is in stock in another warehouse" : Where(serial))}, not here.");
                    }

                    taken.Add(serial);
                }

                // Stock from before serial numbers were turned on is the oldest, so it goes first; then, for our own moves, the serial numbers received first.
                var need = l.Qty - taken.Count;
                var fromNoSerial = Math.Min(need, Math.Max(NoSerial(l.ItemId, from), 0m));
                need -= fromNoSerial;
                if (need > 0m && named)
                {
                    throw new DomainException("stock.serial_name", $"{l.ItemCode}: say which serial numbers go ({BatchPosting.Q(need)} more to name).");
                }

                foreach (var serial in serials.Values.Where(s => s.ItemId == l.ItemId && s.State == SerialState.InStock && s.WarehouseId == from && !taken.Contains(s))
                             .OrderBy(s => s.ReceivedOn).ThenBy(s => s.Number, StringComparer.Ordinal).Take((int)need).ToList())
                {
                    taken.Add(serial);
                    need--;
                }

                if (need > 0m)
                {
                    throw new DomainException("stock.negative", $"{l.ItemCode}: only {BatchPosting.Q(l.Qty - need)} {l.Uom} are in stock, with a serial number or without one.");
                }

                noSerial[(l.ItemId, from)] = NoSerial(l.ItemId, from) - fromNoSerial;
                if (l.TargetWarehouseId is { } target)
                {
                    noSerial[(l.ItemId, target)] = NoSerial(l.ItemId, target) + fromNoSerial;
                }

                foreach (var serial in taken)
                {
                    Move(i, serial, false, () =>
                    {
                        if (l.TargetWarehouseId is { } to)
                        {
                            serial.IntoStock(to, date);
                        }
                        else if (toCustomer)
                        {
                            serial.Deliver(entry.PartyId!.Value, entry.PartyName ?? string.Empty, date, settings.WarrantyDays);
                        }
                        else
                        {
                            serial.Leave(entry.IsReturn || entry.IsWriteOff ? SerialState.Removed : SerialState.Consumed);
                        }
                    });
                    decided.Add(serial.Number);
                }
            }

            lines[i] = l with { Serials = decided.Count > 0 ? decided : null };
        }

        entry.SetLineSerials(lines.Select(l => l.Serials).ToList());
        return new SerialPostingResult(fresh, moves);
    }

    /// <summary>Serial numbers are compared without regard to case or the spaces around them.</summary>
    private sealed class NumberComparer : IEqualityComparer<(Guid, string)>
    {
        public bool Equals((Guid, string) x, (Guid, string) y) => x.Item1 == y.Item1 && string.Equals(x.Item2.Trim(), y.Item2.Trim(), StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((Guid, string) obj) => HashCode.Combine(obj.Item1, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Item2.Trim()));
    }
}
