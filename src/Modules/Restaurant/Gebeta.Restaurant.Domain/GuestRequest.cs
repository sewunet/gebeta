using System.Security.Cryptography;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Domain;

/// <summary>What the QR code on a table stands for. It says nothing about the table itself and cannot be guessed; a new one makes the printed card useless.</summary>
public sealed class TableCode : Entity
{
    public const int Length = 22;

    private TableCode() => Code = string.Empty;

    public Guid CompanyId { get; private set; }
    public Guid OutletId { get; private set; }
    public Guid TableId { get; private set; }
    public string Code { get; private set; }

    public static TableCode For(Outlet outlet, Guid tableId)
    {
        ArgumentNullException.ThrowIfNull(outlet);
        var code = new TableCode { CompanyId = outlet.CompanyId, OutletId = outlet.Id, TableId = tableId };
        code.Renew();
        return code;
    }

    public void Renew() => Code = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public enum GuestRequestKind
{
    Order,

    /// <summary>Please come to the table.</summary>
    Waiter,
    Bill,
}

public enum GuestRequestStatus
{
    Waiting,
    Accepted,
    Refused,
}

public sealed record GuestAddOn(string Name, string? AmharicName);

public sealed record GuestDish(Guid ItemId, string Name, string? AmharicName, decimal Quantity, IReadOnlyList<GuestAddOn> AddOns, string? Note);

/// <summary>
/// What a guest asks for with the QR code of their table. It is only a request: whoever has a photograph of the code can send one, so the kitchen hears of it when a
/// waiter accepts it.
/// </summary>
public sealed class GuestRequest : Entity
{
    /// <summary>After this nobody is waiting at the table any more.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(3);

    private List<GuestDish> _dishes = [];

    private GuestRequest()
    {
    }

    public Guid CompanyId { get; private set; }
    public Guid OutletId { get; private set; }
    public Guid TableId { get; private set; }
    public GuestRequestKind Kind { get; private set; }
    public GuestRequestStatus Status { get; private set; }
    public int Guests { get; private set; }
    public IReadOnlyList<GuestDish> Dishes => _dishes;

    /// <summary>What the guest was shown to pay for it.</summary>
    public decimal Total { get; private set; }
    public DateTimeOffset At { get; private set; }
    public string? Reason { get; private set; }
    public string? HandledBy { get; private set; }
    public DateTimeOffset? HandledAt { get; private set; }

    public static GuestRequest Create(Guid id, TableCode table, GuestRequestKind kind, int guests, IReadOnlyList<GuestDish> dishes, decimal total, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(dishes);
        if (id == Guid.Empty || guests is < 1 or > 100)
        {
            throw new DomainException("restaurant.request", "The request needs a key, and 1 to 100 guests.");
        }

        if ((kind == GuestRequestKind.Order) != (dishes.Count > 0) || dishes.Count > 30 || dishes.Any(d => d.Quantity is < 1m or > 20m || decimal.Truncate(d.Quantity) != d.Quantity || d.Note?.Length > 140))
        {
            throw new DomainException("restaurant.request_dishes", "Order 1 to 30 dishes at a time, 1 to 20 of each, with notes of at most 140 characters.");
        }

        return new GuestRequest
        {
            Id = id, CompanyId = table.CompanyId, OutletId = table.OutletId, TableId = table.TableId, Kind = kind, Guests = guests, _dishes = dishes.ToList(), Total = total, At = at,
        };
    }
}

public interface IGuestRequestRepository
{
    Task<TableCode?> FindCodeAsync(string code, CancellationToken cancellationToken);
    Task<IReadOnlyList<TableCode>> ListCodesAsync(Guid outletId, CancellationToken cancellationToken);
    Task<GuestRequest?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>What a table asked since then, also what was dealt with.</summary>
    Task<IReadOnlyList<GuestRequest>> ListOfTableAsync(Guid outletId, Guid tableId, DateTimeOffset since, CancellationToken cancellationToken);
    Task<IReadOnlyList<GuestRequest>> ListWaitingAsync(Guid outletId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Refuses a request that still waits; false when someone dealt with it already.</summary>
    Task<bool> RefuseAsync(Guid id, string reason, string by, DateTimeOffset at, CancellationToken cancellationToken);
    Task AcceptAsync(Guid id, string by, DateTimeOffset at, CancellationToken cancellationToken);
    void Add(TableCode code);
    void Add(GuestRequest request);
}
