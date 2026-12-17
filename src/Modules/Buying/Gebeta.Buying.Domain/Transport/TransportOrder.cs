using Gebeta.SharedKernel;

namespace Gebeta.Buying.Domain.Transport;

/// <summary>The road distance between two of our warehouses, used to price transport (either direction).</summary>
public sealed class RouteDistance : Entity
{
    private RouteDistance()
    {
    }

    public Guid CompanyId { get; private set; }
    public Guid FromWarehouseId { get; private set; }
    public Guid ToWarehouseId { get; private set; }
    public decimal DistanceKm { get; private set; }

    public static RouteDistance Create(Guid companyId, Guid fromWarehouseId, Guid toWarehouseId, decimal distanceKm)
    {
        if (fromWarehouseId == toWarehouseId)
        {
            throw new DomainException("transport.route", "A route joins two different warehouses.");
        }

        var route = new RouteDistance { CompanyId = companyId, FromWarehouseId = fromWarehouseId, ToWarehouseId = toWarehouseId };
        route.Change(distanceKm);
        return route;
    }

    public bool Joins(Guid a, Guid b) => FromWarehouseId == a && ToWarehouseId == b || FromWarehouseId == b && ToWarehouseId == a;

    public void Change(decimal distanceKm)
    {
        if (distanceKm is <= 0m or > 5_000m || decimal.Round(distanceKm, 1) != distanceKm)
        {
            throw new DomainException("transport.distance", "The distance is a positive number of kilometres (one decimal at most).");
        }

        DistanceKm = distanceKm;
    }
}

/// <param name="DeliveredQty">What arrived, recorded on delivery.</param>
public sealed record TransportLine(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal? DeliveredQty = null);

/// <summary>A change of destination while the truck is on the road: the distance and the freight are worked out again.</summary>
public sealed record DestinationChange(Guid? OldWarehouseId, Guid NewWarehouseId, decimal OldDistanceKm, decimal NewDistanceKm, decimal OldAmount, decimal NewAmount,
    string Reason, string ChangedBy, DateTimeOffset ChangedAt);

public enum TransportStage
{
    Draft,

    /// <summary>Ordered: the truck is loading or on the road.</summary>
    OnTheRoad,

    /// <summary>Arrived; the freight is final and waits for the transporter's bill.</summary>
    Delivered,

    Billed,
    Cancelled,
}

/// <summary>
/// A transport order (docs/modules/buying.md, "Transport orders"): a transporter carries goods from a place or one of our warehouses to one of our
/// warehouses, priced per quintal per kilometre as freight is in Ethiopia. When the weight is not known at loading (the quantity is weighed at the
/// destination) the freight is worked out on delivery. The destination may change while on the road, with a reason, logged. The transporter's bill
/// (a supplier invoice in Accounting, with VAT and withholding) is linked when made.
/// </summary>
public sealed class TransportOrder : DocumentBase
{
    private List<TransportLine> _lines = [];
    private List<DestinationChange> _changes = [];

    private TransportOrder()
    {
        TransporterName = string.Empty;
    }

    private TransportOrder(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        TransporterName = string.Empty;
    }

    public override string DocumentType => "Transport Order";

    public Guid TransporterId { get; private set; }
    public string TransporterName { get; private set; }
    public string? PlateNumber { get; private set; }
    public string? DriverName { get; private set; }
    public string? DriverPhone { get; private set; }

    /// <summary>Goods bought: their freight is part of their cost (billed on 2150, cleared by a landed cost on the receipt).</summary>
    public Guid? PurchaseOrderId { get; private set; }

    public string? PurchaseOrderNumber { get; private set; }

    /// <summary>The stock dispatch (transfer through transit) the truck carries, by number.</summary>
    public string? DispatchReference { get; private set; }

    /// <summary>One of our warehouses, or else a place (the supplier's store, a port).</summary>
    public Guid? FromWarehouseId { get; private set; }

    public string? FromPlace { get; private set; }
    public Guid ToWarehouseId { get; private set; }
    public decimal DistanceKm { get; private set; }
    public decimal RatePerQuintalKm { get; private set; }

    /// <summary>The weight loaded in quintals (100 kg), if known at loading; otherwise set on delivery.</summary>
    public decimal? Quintals { get; private set; }

    public DateOnly? DeliveredOn { get; private set; }
    public Guid? InvoiceId { get; private set; }
    public string? InvoiceNumber { get; private set; }
    public string? Remark { get; private set; }

    public IReadOnlyList<TransportLine> Lines => _lines;
    public IReadOnlyList<DestinationChange> Changes => _changes;

    /// <summary>Quintals × kilometres × rate; zero until the weight is known.</summary>
    public decimal Amount => Price(DistanceKm);

    public TransportStage Stage => DocStatus switch
    {
        DocStatus.Draft => TransportStage.Draft,
        DocStatus.Cancelled => TransportStage.Cancelled,
        _ when InvoiceId is not null => TransportStage.Billed,
        _ when DeliveredOn is not null => TransportStage.Delivered,
        _ => TransportStage.OnTheRoad,
    };

    public static TransportOrder Create(Guid companyId, DateOnly date, (Guid Id, string Name) transporter, Guid? fromWarehouseId, string? fromPlace, Guid toWarehouseId,
        decimal distanceKm, decimal ratePerQuintalKm, decimal? quintals, IReadOnlyList<TransportLine> lines, (Guid Id, string Number)? purchaseOrder, string? dispatchReference,
        string? plateNumber, string? driverName, string? driverPhone, string? remark)
    {
        ArgumentNullException.ThrowIfNull(lines);
        fromPlace = string.IsNullOrWhiteSpace(fromPlace) ? null : fromPlace.Trim();
        if (fromWarehouseId is null == fromPlace is null)
        {
            throw new DomainException("transport.from", "Say where the goods are loaded: one of our warehouses or a place.");
        }

        if (fromWarehouseId == toWarehouseId)
        {
            throw new DomainException("transport.route", "The goods go to a different warehouse from the one they leave.");
        }

        if (ratePerQuintalKm is <= 0m or > 1_000m || decimal.Round(ratePerQuintalKm, 4) != ratePerQuintalKm)
        {
            throw new DomainException("transport.rate", "The rate is a positive amount per quintal per kilometre (at most four decimals).");
        }

        if (purchaseOrder is not null && dispatchReference is not null && !string.IsNullOrWhiteSpace(dispatchReference))
        {
            throw new DomainException("transport.reference", "A truck carries goods bought (a purchase order) or goods moved between our stores (a dispatch), not both.");
        }

        if (lines.Any(l => l.Qty <= 0m))
        {
            throw new DomainException("transport.lines", "Every item carried has a positive quantity.");
        }

        var order = new TransportOrder(companyId, date)
        {
            TransporterId = transporter.Id, TransporterName = transporter.Name, FromWarehouseId = fromWarehouseId, FromPlace = fromPlace, ToWarehouseId = toWarehouseId,
            RatePerQuintalKm = ratePerQuintalKm, _lines = lines.Select(l => l with { DeliveredQty = null }).ToList(),
            PurchaseOrderId = purchaseOrder?.Id, PurchaseOrderNumber = purchaseOrder?.Number, DispatchReference = Clean(dispatchReference),
            PlateNumber = Clean(plateNumber)?.ToUpperInvariant(), DriverName = Clean(driverName), DriverPhone = Clean(driverPhone), Remark = Clean(remark),
        };
        order.DistanceKm = CheckDistance(distanceKm);
        order.Quintals = quintals is null ? null : CheckQuintals(quintals.Value);
        return order;
    }

    /// <summary>The truck goes elsewhere: the new destination's distance prices the freight from now on.</summary>
    public DestinationChange ChangeDestination(Guid newWarehouseId, decimal newDistanceKm, string reason, string changedBy, DateTimeOffset at)
    {
        if (Stage != TransportStage.OnTheRoad)
        {
            throw new DomainException("transport.stage", "Only a truck on the road can change destination.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("transport.reason", "Say why the destination changed.");
        }

        if (newWarehouseId == ToWarehouseId || newWarehouseId == FromWarehouseId)
        {
            throw new DomainException("transport.route", "Choose another destination than where the goods are going or come from.");
        }

        var change = new DestinationChange(ToWarehouseId, newWarehouseId, DistanceKm, CheckDistance(newDistanceKm), Amount, Price(newDistanceKm), reason.Trim(), changedBy, at);
        _changes = [.. _changes, change];
        (ToWarehouseId, DistanceKm) = (newWarehouseId, newDistanceKm);
        return change;
    }

    /// <summary>The goods arrived: what was delivered of each line, and the weight when it was not known at loading.</summary>
    public void Deliver(DateOnly date, decimal? quintals, IReadOnlyList<decimal>? deliveredQtys)
    {
        if (Stage != TransportStage.OnTheRoad)
        {
            throw new DomainException("transport.stage", "Only a truck on the road is delivered.");
        }

        if (date < PostingDate)
        {
            throw new DomainException("transport.date", "Goods cannot arrive before they were loaded.");
        }

        if (quintals is { } q)
        {
            Quintals = CheckQuintals(q);
        }
        else if (Quintals is null)
        {
            throw new DomainException("transport.weight", "The weight was not known at loading: give the quintals weighed on arrival.");
        }

        deliveredQtys ??= _lines.Select(l => l.Qty).ToList();
        if (deliveredQtys.Count != _lines.Count || deliveredQtys.Any(q2 => q2 < 0m))
        {
            throw new DomainException("transport.lines", "Give what was delivered of every item carried (zero or more).");
        }

        _lines = _lines.Select((l, i) => l with { DeliveredQty = deliveredQtys[i] }).ToList();
        DeliveredOn = date;
    }

    /// <summary>Links the transporter's bill (a purchase invoice for this freight).</summary>
    /// <param name="invoiceNumber">None while the bill is a draft (numbered when posted).</param>
    public void RecordBill(Guid invoiceId, string? invoiceNumber)
    {
        if (Stage != TransportStage.Delivered)
        {
            throw new DomainException("transport.stage", Stage == TransportStage.Billed ? $"{Name} is already billed ({InvoiceNumber})." : "Only a delivered transport is billed.");
        }

        (InvoiceId, InvoiceNumber) = (invoiceId, invoiceNumber);
    }

    /// <summary>The bill was cancelled: the freight waits for a new bill.</summary>
    public void ClearBill()
    {
        if (Stage != TransportStage.Billed)
        {
            throw new DomainException("transport.stage", "This transport has no bill.");
        }

        (InvoiceId, InvoiceNumber) = (null, null);
    }

    protected override void OnCancel()
    {
        if (InvoiceId is not null)
        {
            throw new DomainException("transport.billed", $"{Name} is billed ({InvoiceNumber}); cancel the bill first.");
        }
    }

    private decimal Price(decimal km) => Quintals is { } q ? Rounding.ToCurrency(q * km * RatePerQuintalKm) : 0m;

    private static decimal CheckDistance(decimal km) => km is > 0m and <= 5_000m && decimal.Round(km, 1) == km
        ? km
        : throw new DomainException("transport.distance", "The distance is a positive number of kilometres (one decimal at most).");

    private static decimal CheckQuintals(decimal q) => q is > 0m and <= 100_000m && decimal.Round(q, 2) == q
        ? q
        : throw new DomainException("transport.weight", "The weight is a positive number of quintals (two decimals at most).");

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public interface ITransportRepository
{
    Task<TransportOrder?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<TransportOrder>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(TransportOrder order);

    Task<IReadOnlyList<RouteDistance>> RoutesAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(RouteDistance route);
    void Remove(RouteDistance route);
}
