using Gebeta.Accounting.Domain.Ledger;
using Gebeta.SharedKernel;

namespace Gebeta.Accounting.Domain.Invoicing;

/// <summary>
/// Ethiopian VAT and withholding rules as data (docs/ethiopia.md). Defaults: VAT 15% (VAT Proclamation
/// 1341/2024); withholding 3% on goods above ETB 20,000 and services above ETB 10,000 per contract (Income Tax (Amendment) Proclamation
/// 1395/2025; before it 2% above ETB 10,000 and ETB 3,000 under Proclamation 979/2016, Art. 53: see <see cref="EthiopianBefore1395"/>),
/// tested on the invoice's whole net total (the services threshold when any line is a service),
/// and only in B2B and B2G dealings. A supplier who gives no TIN is withheld on at 30% instead (Proclamation 979/2016, Art. 92(4)).
/// </summary>
/// <param name="TotGoodsRatePercent">Turnover tax (Proclamation 308/2002, as amended) for a seller not registered for VAT: goods 2%.</param>
/// <param name="TotServicesRatePercent">Services 10%.</param>
/// <param name="TotLowerServicesRatePercent">Contractors, grain mills, tractors and combine harvesters: 2%. VERIFY the TOT rates in force.</param>
public sealed record TaxRules(decimal VatRatePercent, decimal WithholdingRatePercent, decimal WithholdingGoodsThreshold, decimal WithholdingServicesThreshold,
    decimal WithholdingNoTinRatePercent = 30m, decimal TotGoodsRatePercent = 2m, decimal TotServicesRatePercent = 10m, decimal TotLowerServicesRatePercent = 2m)
{
    public static TaxRules EthiopianDefault { get; } = new(15m, 3m, 20_000m, 10_000m, 30m, 2m, 10m, 2m);

    /// <summary>Withholding as it was before Proclamation 1395/2025: 2% on goods above ETB 10,000 and services above ETB 3,000.</summary>
    public static TaxRules EthiopianBefore1395 { get; } = EthiopianDefault with { WithholdingRatePercent = 2m, WithholdingGoodsThreshold = 10_000m, WithholdingServicesThreshold = 3_000m };

    /// <summary>
    /// The day the 3% rate and the higher thresholds took effect for withholding. VERIFY against the Negarit Gazeta: EY and KPMG give 7 August 2025,
    /// others 1 August 2025.
    /// </summary>
    public static DateOnly Proclamation1395From { get; } = new(2025, 8, 7);
}

/// <summary>The turnover tax a seller not registered for VAT charges: a rate for goods and one for services.</summary>
public sealed record TurnoverTaxRates(decimal GoodsPercent, decimal ServicesPercent);

/// <summary>
/// The person a purchase voucher names: who actually sold the goods or services (a farmer, a casual labourer, a small trader without a TIN), when the
/// party is a general one such as "Local farmers" or the person themselves.
/// </summary>
public sealed record VoucherSeller(string Name, string? IdNumber, string? Address, string? Phone);

public enum InvoiceKind
{
    Sales,
    Purchase,
}

/// <summary>An invoice line. <see cref="AccountCode"/> is the income (sales) or expense/asset (purchase) account.</summary>
public sealed record InvoiceLine(string Description, decimal Quantity, decimal Rate, string AccountCode, bool IsService, bool VatApplicable = true, Guid? ItemId = null,
    string? ItemCode = null, PackedQty? Pack = null)
{
    public decimal Amount => Pack?.Net() ?? Rounding.ToCurrency(Quantity * Rate);
}

/// <summary>Money a till took into an account; below zero when more was given back.</summary>
public sealed record TillReceipt(string AccountCode, string Description, decimal Amount);

/// <summary>
/// A sales or purchase invoice. Submitting posts it to the general ledger as a journal (receivable or payable,
/// income or expense, VAT, withholding); payments reduce <see cref="Outstanding"/>.
/// </summary>
public sealed class Invoice : DocumentBase
{
    public const string ReceivableAccount = "1200";
    public const string InputVatAccount = "1250";
    public const string WithholdingReceivableAccount = "1260";
    public const string PayableAccount = "2100";
    public const string OutputVatAccount = "2300";
    public const string TurnoverTaxPayableAccount = "2310";
    public const string WithholdingPayableAccount = "2400";

    private List<InvoiceLine> _lines = [];
    private List<TillReceipt> _tillReceipts = [];

    private Invoice()
    {
        PartyName = string.Empty;
    }

    private Invoice(Guid companyId, DateOnly postingDate)
        : base(companyId, postingDate)
    {
        PartyName = string.Empty;
    }

    public override string DocumentType => (Kind, IsReturn) switch
    {
        (InvoiceKind.Sales, false) => "Sales Invoice",
        (InvoiceKind.Purchase, false) => "Purchase Invoice",
        (InvoiceKind.Sales, true) => "Credit Note",
        _ => "Debit Note",
    };

    public InvoiceKind Kind { get; private set; }

    /// <summary>A credit note (sales) or debit note (purchase) against <see cref="ReturnAgainstId"/>: reverses part or all of it.</summary>
    public bool IsReturn { get; private set; }

    public Guid? ReturnAgainstId { get; private set; }
    public string? ReturnAgainstNumber { get; private set; }

    /// <summary>An open invoice brought in at cut-over: its balance is already in the opening balances journal, so it posts nothing.</summary>
    public bool IsOpening { get; private set; }
    public Guid PartyId { get; private set; }
    public string PartyName { get; private set; }
    public string? PartyTin { get; private set; }

    /// <summary>The supplier's own invoice number (purchases).</summary>
    public string? SupplierInvoiceNumber { get; private set; }

    /// <summary>The purchase or sales order this invoice bills (its number), so the order can show what is billed.</summary>
    public string? OrderReference { get; private set; }

    public void SetOrderReference(string? orderReference)
    {
        if (DocStatus != DocStatus.Draft)
        {
            throw new DomainException("accounting.order_reference", "The order can only be set on a draft invoice.");
        }

        OrderReference = string.IsNullOrWhiteSpace(orderReference) ? null : orderReference.Trim();
    }

    /// <summary>
    /// The number on the supplier's tax invoice, entered on a draft once the paper invoice arrives (a recurring rent or service invoice is made before
    /// the landlord's or supplier's invoice is in hand).
    /// </summary>
    public void SetSupplierInvoiceNumber(string? number)
    {
        if (DocStatus != DocStatus.Draft || Kind != InvoiceKind.Purchase || IsReturn)
        {
            throw new DomainException("accounting.supplier_invoice_number", "The supplier's invoice number can only be changed on a draft purchase invoice.");
        }

        if (number is { Length: > 60 })
        {
            throw new DomainException("accounting.supplier_invoice_number", "The supplier's invoice number takes at most 60 characters.");
        }

        SupplierInvoiceNumber = string.IsNullOrWhiteSpace(number) ? null : number.Trim();
    }

    /// <summary>
    /// Who submitted this purchase invoice although it bills more than was received or ordered, or above the order rate, and when: the record an auditor
    /// asks for.
    /// </summary>
    public string? MatchAcceptedBy { get; private set; }

    public DateTimeOffset? MatchAcceptedAt { get; private set; }

    public void AcceptMatchDifferences(string? user, DateTimeOffset at)
    {
        if (DocStatus != DocStatus.Draft || Kind != InvoiceKind.Purchase)
        {
            throw new DomainException("accounting.match_accept", "Differences with the order are accepted only when a purchase invoice is submitted.");
        }

        MatchAcceptedBy = string.IsNullOrWhiteSpace(user) ? "unknown" : user;
        MatchAcceptedAt = at;
    }

    public DateOnly DueDate { get; private set; }
    public IReadOnlyList<InvoiceLine> Lines => _lines;
    public decimal NetTotal { get; private set; }
    public decimal VatAmount { get; private set; }

    /// <summary>Turnover tax charged on a sale by a company not registered for VAT (never together with VAT), and the rates used.</summary>
    public decimal TotAmount { get; private set; }

    public decimal TotGoodsRatePercent { get; private set; }
    public decimal TotServicesRatePercent { get; private set; }
    public decimal WithholdingAmount { get; private set; }

    /// <summary>The amount withholding was taken on (goods and/or services above their thresholds) and the rate used, as on the receipt.</summary>
    public decimal WithholdingBase { get; private set; }

    public decimal WithholdingRatePercent { get; private set; }

    /// <summary>The numbered withholding receipt given to the supplier (purchases with withholding, assigned on submit).</summary>
    public string? WithholdingReceiptNumber { get; private set; }

    /// <summary>
    /// The seller on the purchase voucher (see <see cref="NeedsPurchaseVoucher"/>): name, and their ID card number or address so the purchase can be
    /// traced, and a phone.
    /// </summary>
    public string? SellerName { get; private set; }

    public string? SellerIdNumber { get; private set; }
    public string? SellerAddress { get; private set; }
    public string? SellerPhone { get; private set; }

    /// <summary>The purchase voucher number (<c>PV-</c>), assigned on submit to a purchase that needs one.</summary>
    public string? PurchaseVoucherNumber { get; private set; }

    /// <summary>
    /// A purchase from a supplier without a TIN who gives no invoice (no supplier invoice number): the company makes out a purchase voucher, signed by
    /// the seller, as its evidence of the purchase.
    /// </summary>
    public bool NeedsPurchaseVoucher => Kind == InvoiceKind.Purchase && !IsReturn && !IsOpening && string.IsNullOrWhiteSpace(PartyTin) && SupplierInvoiceNumber is null;

    /// <summary>Names the seller for the purchase voucher (a draft only); none means the party.</summary>
    public void SetSeller(VoucherSeller? seller)
    {
        if (DocStatus != DocStatus.Draft || Kind != InvoiceKind.Purchase || IsReturn)
        {
            throw new DomainException("accounting.voucher_seller", "The seller is set on a draft purchase invoice.");
        }

        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        SellerName = Clean(seller?.Name);
        SellerIdNumber = Clean(seller?.IdNumber);
        SellerAddress = Clean(seller?.Address);
        SellerPhone = Clean(seller?.Phone);
    }

    /// <summary>Gives the submitted purchase its purchase voucher number.</summary>
    public void AssignPurchaseVoucher(string number)
    {
        if (DocStatus != DocStatus.Submitted || !NeedsPurchaseVoucher || PurchaseVoucherNumber is not null)
        {
            throw new DomainException("accounting.purchase_voucher", "Only a submitted purchase from a supplier without a TIN or invoice gets one purchase voucher.");
        }

        PurchaseVoucherNumber = number;
    }

    protected override void ValidateForSubmit()
    {
        if (NeedsPurchaseVoucher && (SellerIdNumber is null && SellerAddress is null))
        {
            throw new DomainException("accounting.voucher_seller_required",
                $"{PartyName} has no TIN and there is no supplier invoice number, so a purchase voucher is made out: give the seller's ID number or address "
                + "(and their name, when the party is a general one), or enter the supplier's invoice number.");
        }
    }

    /// <summary>What was supplied, as the withholding declaration asks: goods, services, or both.</summary>
    public string SupplyType => (_lines.Any(l => !l.IsService), _lines.Any(l => l.IsService)) switch
    {
        (true, true) => "Goods and services",
        (false, true) => "Services",
        _ => "Goods",
    };

    /// <summary>Net plus VAT: the invoice total.</summary>
    public decimal GrandTotal => NetTotal + VatAmount + TotAmount;

    /// <summary>What the buyer actually pays: the total less withholding.</summary>
    public decimal PayableAmount => GrandTotal - WithholdingAmount;

    /// <summary>Money taken at the till for this sale (a restaurant's shift), per account; on a credit note, money paid out.</summary>
    public IReadOnlyList<TillReceipt> TillReceipts => _tillReceipts;

    /// <summary>The number of the cashier shift the sale was made in.</summary>
    public string? TillShift { get; private set; }

    /// <summary>The part settled at the till, which never was a customer's debt.</summary>
    public decimal PaidAtTill { get; private set; }

    /// <summary>What the party is to pay (or, on a return, no longer has to) after the sale: the payable amount less what the till took.</summary>
    public decimal Owed => PayableAmount - PaidAtTill;

    public decimal Outstanding { get; private set; }

    /// <summary>
    /// A sale made at a till, or (with <paramref name="against"/>) money given back for one, with the tax as it was charged to the guests: it is not
    /// worked out again, so the books agree with the receipts to the santim. The till's money goes straight to its accounts; only credit is owed.
    /// </summary>
    /// <param name="id">The id of the sale in the module it comes from, so that it is recorded once.</param>
    /// <param name="withheld">Income tax the buyer withheld from the price before VAT (a receivable against their receipt); the receipts cover the rest.</param>
    public static Invoice CreateFromTill(Guid id, Guid companyId, Guid partyId, string partyName, string? partyTin, DateOnly postingDate, DateOnly dueDate,
        IReadOnlyList<InvoiceLine> lines, decimal vat, decimal turnoverTax, decimal turnoverTaxPercent, IReadOnlyList<TillReceipt> receipts, string shift, string reference,
        (Guid Id, string Number)? against, decimal withheld = 0m, decimal withholdingPercent = 0m)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(receipts);
        var invoice = new Invoice(companyId, postingDate)
        {
            Id = id, Kind = InvoiceKind.Sales, PartyId = partyId, PartyName = partyName, PartyTin = partyTin, DueDate = dueDate, _lines = lines.ToList(),
            NetTotal = lines.Sum(l => l.Amount), VatAmount = vat, TotAmount = turnoverTax, TotGoodsRatePercent = 0m, TotServicesRatePercent = turnoverTax > 0m ? turnoverTaxPercent : 0m,
            _tillReceipts = receipts.ToList(), PaidAtTill = receipts.Sum(r => r.Amount), OrderReference = reference, TillShift = shift,
            IsReturn = against is not null, ReturnAgainstId = against?.Id, ReturnAgainstNumber = against?.Number,
            WithholdingAmount = withheld, WithholdingBase = withheld > 0m ? lines.Sum(l => l.Amount) : 0m, WithholdingRatePercent = withheld > 0m ? withholdingPercent : 0m,
        };
        if (lines.Count == 0 || vat < 0m || turnoverTax < 0m || withheld < 0m || withheld > invoice.NetTotal || (vat > 0m && turnoverTax > 0m) || invoice.Owed < 0m)
        {
            throw new DomainException("accounting.till_sale", $"The sale {reference} does not add up: {invoice.PayableAmount} sold, {invoice.PaidAtTill} received.");
        }

        invoice.Outstanding = invoice.IsReturn ? 0m : invoice.Owed;
        return invoice;
    }

    /// <param name="vatCharged">Sales: our company is VAT-registered. Purchases: the supplier is.</param>
    /// <param name="withholdingApplies">Purchases: we are a withholding agent. Sales: the customer withholds from us.</param>
    public static Invoice Create(InvoiceKind kind, Guid companyId, Guid partyId, string partyName, string? partyTin, DateOnly postingDate, DateOnly dueDate,
        IReadOnlyList<InvoiceLine> lines, TaxRules rules, bool vatCharged, bool withholdingApplies, string? supplierInvoiceNumber = null,
        TurnoverTaxRates? turnoverTax = null) =>
        Build(kind, companyId, partyId, partyName, partyTin, postingDate, dueDate, lines, rules, vatCharged, withholdingApplies ? Withholding.AboveThresholds : Withholding.None,
            supplierInvoiceNumber, turnoverTax: turnoverTax);

    /// <summary>
    /// A credit note (sales) or debit note (purchase) for some or all of a submitted invoice. VAT follows the original;
    /// withholding is taken at the same rate when the original had any, without the thresholds. It reduces what is
    /// still owed on the original, so it cannot exceed the outstanding amount (refunds of paid invoices are not handled yet).
    /// </summary>
    public static Invoice CreateReturn(Invoice original, DateOnly postingDate, IReadOnlyList<InvoiceLine> lines, TaxRules rules)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (original.DocStatus != DocStatus.Submitted || original.IsReturn || original.IsOpening)
        {
            throw new DomainException("accounting.return_source", "A return can only be made against a submitted invoice.");
        }

        if (postingDate < original.PostingDate)
        {
            throw new DomainException("accounting.return_date", "A return cannot be dated before its invoice.");
        }

        var note = Build(original.Kind, original.CompanyId, original.PartyId, original.PartyName, original.PartyTin, postingDate, postingDate, lines, rules,
            original.VatAmount > 0m, original.WithholdingAmount > 0m ? Withholding.FlatRate : Withholding.None, original.SupplierInvoiceNumber, original.WithholdingRatePercent,
            original.TotAmount > 0m ? new TurnoverTaxRates(original.TotGoodsRatePercent, original.TotServicesRatePercent) : null);
        if (note.PayableAmount > original.Outstanding)
        {
            throw new DomainException("accounting.return_exceeds", $"The return ({note.PayableAmount}) is more than is still owed on {original.Name} ({original.Outstanding}).");
        }

        note.IsReturn = true;
        note.OrderReference = original.OrderReference;
        note.ReturnAgainstId = original.Id;
        note.ReturnAgainstNumber = original.Name;
        note.Outstanding = 0m;
        return note;
    }

    /// <summary>An invoice still open at cut-over, for its outstanding amount only (no VAT or withholding; those were dealt with in the old system).</summary>
    public static Invoice CreateOpening(InvoiceKind kind, Guid companyId, Guid partyId, string partyName, string? partyTin, DateOnly postingDate, DateOnly dueDate,
        decimal amount, string? reference)
    {
        if (amount <= 0m)
        {
            throw new DomainException("accounting.opening_amount", "An opening invoice needs a positive outstanding amount.");
        }

        var line = new InvoiceLine($"Opening balance{(string.IsNullOrWhiteSpace(reference) ? "" : " " + reference.Trim())}", 1m, amount,
            kind == InvoiceKind.Sales ? ReceivableAccount : PayableAccount, false, false);
        var invoice = Build(kind, companyId, partyId, partyName, partyTin, postingDate, postingDate, [line], TaxRules.EthiopianDefault, false, Withholding.None, reference);
        invoice.IsOpening = true;
        invoice.DueDate = dueDate; // may be before the cut-over date: the invoice can already be overdue
        return invoice;
    }

    private enum Withholding
    {
        None,
        AboveThresholds,
        FlatRate,
    }

    private static Invoice Build(InvoiceKind kind, Guid companyId, Guid partyId, string partyName, string? partyTin, DateOnly postingDate, DateOnly dueDate,
        IReadOnlyList<InvoiceLine> lines, TaxRules rules, bool vatCharged, Withholding withholdingMode, string? supplierInvoiceNumber,
        decimal? flatRatePercent = null, TurnoverTaxRates? turnoverTax = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(rules);
        if (lines.Count == 0 || lines.Any(l => l.Quantity <= 0m || l.Rate < 0m || string.IsNullOrWhiteSpace(l.AccountCode) || string.IsNullOrWhiteSpace(l.Description)))
        {
            throw new DomainException("accounting.invoice_lines", "An invoice needs lines with a description, an account, a positive quantity and a rate.");
        }

        if (dueDate < postingDate)
        {
            throw new DomainException("accounting.invoice_due", "The due date cannot be before the invoice date.");
        }

        var net = lines.Sum(l => l.Amount);
        var vat = vatCharged ? Rounding.ToCurrency(lines.Where(l => l.VatApplicable).Sum(l => l.Amount) * rules.VatRatePercent / 100m) : 0m;

        // Turnover tax, line by line like VAT (exempt lines carry neither), and never on top of VAT.
        if (turnoverTax is not null && (vatCharged || kind != InvoiceKind.Sales))
        {
            throw new DomainException("accounting.turnover_tax", "Turnover tax is charged only on sales by a company not registered for VAT.");
        }

        var tot = turnoverTax is { } t
            ? Rounding.ToCurrency(lines.Where(l => l.VatApplicable).Sum(l => l.Amount * (l.IsService ? t.ServicesPercent : t.GoodsPercent)) / 100m)
            : 0m;

        var withholdingBase = 0m;
        if (withholdingMode == Withholding.FlatRate)
        {
            withholdingBase = net;
        }
        else if (withholdingMode == Withholding.AboveThresholds)
        {
            // VAT is worked out line by line (only VAT-able lines); withholding on the invoice as a whole: the whole net total once it is above the
            // threshold, the services threshold when any line is a service, the goods threshold when all are goods.
            var threshold = lines.Any(l => l.IsService) ? rules.WithholdingServicesThreshold : rules.WithholdingGoodsThreshold;
            withholdingBase = net > threshold ? net : 0m;
        }

        // A return takes the original's rate; a purchase from a supplier without a TIN is withheld on at the higher no-TIN rate.
        var rate = withholdingMode == Withholding.FlatRate && flatRatePercent is { } original ? original
            : kind == InvoiceKind.Purchase && string.IsNullOrWhiteSpace(partyTin) ? rules.WithholdingNoTinRatePercent
            : rules.WithholdingRatePercent;
        var withholding = Rounding.ToCurrency(withholdingBase * rate / 100m);

        var invoice = new Invoice(companyId, postingDate)
        {
            Kind = kind, PartyId = partyId, PartyName = partyName, PartyTin = partyTin, DueDate = dueDate,
            SupplierInvoiceNumber = string.IsNullOrWhiteSpace(supplierInvoiceNumber) ? null : supplierInvoiceNumber.Trim(),
            _lines = lines.ToList(), NetTotal = net, VatAmount = vat, WithholdingAmount = withholding,
            WithholdingBase = withholding > 0m ? withholdingBase : 0m, WithholdingRatePercent = withholding > 0m ? rate : 0m,
            TotAmount = tot, TotGoodsRatePercent = tot > 0m ? turnoverTax!.GoodsPercent : 0m, TotServicesRatePercent = tot > 0m ? turnoverTax!.ServicesPercent : 0m,
        };
        invoice.Outstanding = invoice.PayableAmount;
        return invoice;
    }

    /// <summary>Journal lines as account codes, balanced by construction. A return posts the same lines with sides swapped; an opening invoice posts nothing.</summary>
    public IReadOnlyList<(string AccountCode, decimal Debit, decimal Credit, string Description)> JournalLines()
    {
        if (IsOpening)
        {
            return [];
        }

        var lines = InvoiceSideLines();
        return IsReturn ? lines.Select(l => (l.AccountCode, l.Credit, l.Debit, l.Description)).ToList() : lines;
    }

    private List<(string AccountCode, decimal Debit, decimal Credit, string Description)> InvoiceSideLines()
    {
        var label = $"{DocumentType} {Name} · {PartyName}";
        var result = new List<(string, decimal, decimal, string)>();
        if (Kind == InvoiceKind.Sales)
        {
            result.Add((ReceivableAccount, Owed, 0m, label));
            result.AddRange(_tillReceipts.Select(r => (r.AccountCode, Math.Max(r.Amount, 0m), Math.Max(-r.Amount, 0m), $"{r.Description} {OrderReference}")));
            if (WithholdingAmount > 0m)
            {
                result.Add((WithholdingReceivableAccount, WithholdingAmount, 0m, $"Withholding by {PartyName}"));
            }

            result.AddRange(_lines.GroupBy(l => l.AccountCode).Select(g => (g.Key, 0m, g.Sum(l => l.Amount), label)));
            if (VatAmount > 0m)
            {
                result.Add((OutputVatAccount, 0m, VatAmount, $"Output VAT {Name}"));
            }

            if (TotAmount > 0m)
            {
                result.Add((TurnoverTaxPayableAccount, 0m, TotAmount, $"Turnover tax {Name}"));
            }
        }
        else
        {
            result.AddRange(_lines.GroupBy(l => l.AccountCode).Select(g => (g.Key, g.Sum(l => l.Amount), 0m, label)));
            if (VatAmount > 0m)
            {
                result.Add((InputVatAccount, VatAmount, 0m, $"Input VAT {Name}"));
            }

            result.Add((PayableAccount, 0m, PayableAmount, label));
            if (WithholdingAmount > 0m)
            {
                result.Add((WithholdingPayableAccount, 0m, WithholdingAmount, $"Withholding from {PartyName}"));
            }
        }

        return result;
    }

    public void ApplyPayment(decimal amount)
    {
        if (DocStatus != DocStatus.Submitted)
        {
            throw new DomainException("accounting.invoice_not_submitted", "Only a submitted invoice can be paid.");
        }

        if (amount <= 0m || amount > Outstanding)
        {
            throw new DomainException("accounting.payment_amount", $"The payment must be between 0 and the outstanding {Outstanding}.");
        }

        Outstanding -= amount;
    }

    /// <summary>Gives the submitted purchase invoice its withholding receipt number.</summary>
    public void AssignWithholdingReceipt(string number)
    {
        if (Kind != InvoiceKind.Purchase || IsReturn || WithholdingAmount <= 0m || DocStatus != DocStatus.Submitted)
        {
            throw new DomainException("accounting.withholding_receipt", "Only a submitted purchase invoice with withholding gets a withholding receipt.");
        }

        if (WithholdingReceiptNumber is not null)
        {
            throw new DomainException("accounting.withholding_receipt", $"{Name} already has withholding receipt {WithholdingReceiptNumber}.");
        }

        WithholdingReceiptNumber = number;
    }

    public bool NeedsWithholdingReceipt => Kind == InvoiceKind.Purchase && !IsReturn && WithholdingAmount > 0m;

    /// <summary>A cancelled payment puts its amount back on the invoice.</summary>
    public void ReversePayment(decimal amount)
    {
        if (amount <= 0m || Outstanding + amount > Owed)
        {
            throw new DomainException("accounting.payment_reversal", "The payment does not belong to what was paid on this invoice.");
        }

        Outstanding += amount;
    }

    /// <summary>A submitted credit or debit note reduces what is owed; cancelling it puts the amount back.</summary>
    public void ApplyReturn(Invoice note)
    {
        ArgumentNullException.ThrowIfNull(note);
        if (!note.IsReturn || note.ReturnAgainstId != Id)
        {
            throw new DomainException("accounting.return_source", "This note is not against this invoice.");
        }

        if (note.PaidAtTill == 0m)
        {
            ApplyPayment(note.PayableAmount);
        }
        else if (note.Owed > 0m)
        {
            ApplyPayment(note.Owed);
        }
    }

    public void ReverseReturn(Invoice note)
    {
        ArgumentNullException.ThrowIfNull(note);
        if (note.Owed > 0m || note.PaidAtTill == 0m)
        {
            ReversePayment(note.Owed);
        }
    }

    protected override void OnCancel()
    {
        if (!IsReturn && Outstanding != Owed)
        {
            throw new DomainException("accounting.invoice_paid", "This invoice has payments or returns; cancel them first.");
        }
    }
}

public enum PaymentKind
{
    Receive,
    Pay,
}

/// <summary>The part of a payment that settles one invoice.</summary>
public sealed class PaymentAllocation
{
    private PaymentAllocation()
    {
    }

    public PaymentAllocation(Guid invoiceId, string? invoiceNumber, decimal amount)
    {
        InvoiceId = invoiceId;
        InvoiceNumber = invoiceNumber;
        Amount = amount;
    }

    public Guid InvoiceId { get; private set; }
    public string? InvoiceNumber { get; private set; }
    public decimal Amount { get; private set; }
}

/// <summary>
/// A payment received from a customer or paid to a supplier. One payment can settle several invoices of the same
/// party (one cheque or transfer for many invoices); each invoice's share is an allocation.
/// </summary>
public sealed class Payment : DocumentBase
{
    private List<PaymentAllocation> _allocations = [];

    private Payment()
    {
        PartyName = string.Empty;
        BankAccountCode = string.Empty;
    }

    private Payment(Guid companyId, DateOnly postingDate)
        : base(companyId, postingDate)
    {
        PartyName = string.Empty;
        BankAccountCode = string.Empty;
    }

    public override string DocumentType => "Payment";

    public PaymentKind Kind { get; private set; }
    public Guid PartyId { get; private set; }
    public string PartyName { get; private set; }
    public IReadOnlyList<PaymentAllocation> Allocations => _allocations;
    public decimal Amount { get; private set; }
    public string BankAccountCode { get; private set; }
    public string? Reference { get; private set; }

    /// <summary>A supplier paid by an employee out of their advance (HR): the payment comes from 1400 Employee Advances instead of the bank.</summary>
    public Guid? EmployeeAdvanceId { get; private set; }

    public void FromEmployeeAdvance(Guid advanceId)
    {
        if (Kind != PaymentKind.Pay || BankAccountCode != EmployeeAdvancesAccount)
        {
            throw new DomainException("accounting.payment_advance", "Only a supplier payment from Employee Advances (1400) is paid out of an employee's advance.");
        }

        EmployeeAdvanceId = advanceId;
    }

    public const string EmployeeAdvancesAccount = "1400";

    public static Payment Create(Invoice invoice, decimal amount, DateOnly date, string bankAccountCode, string? reference) =>
        Create([(invoice, amount)], date, bankAccountCode, reference);

    /// <summary>Applies each share to its invoice; all invoices must be submitted, of one company, one party and one kind.</summary>
    public static Payment Create(IReadOnlyList<(Invoice Invoice, decimal Amount)> shares, DateOnly date, string bankAccountCode, string? reference)
    {
        ArgumentNullException.ThrowIfNull(shares);
        if (shares.Count == 0)
        {
            throw new DomainException("accounting.payment_empty", "A payment needs at least one invoice.");
        }

        var first = shares[0].Invoice;
        if (shares.Any(s => s.Invoice.CompanyId != first.CompanyId || s.Invoice.PartyId != first.PartyId || s.Invoice.Kind != first.Kind))
        {
            throw new DomainException("accounting.payment_mixed", "One payment can only settle invoices of the same customer or supplier.");
        }

        if (shares.Any(s => s.Invoice.IsReturn))
        {
            throw new DomainException("accounting.payment_return", "Credit and debit notes are not paid; they reduce their invoice.");
        }

        if (shares.Select(s => s.Invoice.Id).Distinct().Count() != shares.Count)
        {
            throw new DomainException("accounting.payment_duplicate", "Each invoice can appear only once in a payment.");
        }

        foreach (var (invoice, amount) in shares)
        {
            invoice.ApplyPayment(Rounding.ToCurrency(amount));
        }

        return new Payment(first.CompanyId, date)
        {
            Kind = first.Kind == InvoiceKind.Sales ? PaymentKind.Receive : PaymentKind.Pay, PartyId = first.PartyId, PartyName = first.PartyName,
            _allocations = shares.Select(s => new PaymentAllocation(s.Invoice.Id, s.Invoice.Name, Rounding.ToCurrency(s.Amount))).ToList(),
            Amount = shares.Sum(s => Rounding.ToCurrency(s.Amount)),
            BankAccountCode = string.IsNullOrWhiteSpace(bankAccountCode) ? EthiopianChartOfAccounts.Bank : bankAccountCode.Trim(),
            Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(),
        };
    }

    /// <summary>Cancels the payment and puts each share back on its invoice (pass the invoices it settled).</summary>
    public void CancelAgainst(IReadOnlyList<Invoice> invoices)
    {
        ArgumentNullException.ThrowIfNull(invoices);
        Cancel();
        foreach (var allocation in _allocations)
        {
            var invoice = invoices.FirstOrDefault(i => i.Id == allocation.InvoiceId)
                ?? throw new DomainException("accounting.payment_invoice", $"Invoice {allocation.InvoiceNumber} of this payment is missing.");
            invoice.ReversePayment(allocation.Amount);
        }
    }

    public IReadOnlyList<(string AccountCode, decimal Debit, decimal Credit, string Description)> JournalLines()
    {
        var label = $"Payment {Name} · {PartyName} · {string.Join(", ", _allocations.Select(a => a.InvoiceNumber))}";
        if (label.Length > 300)
        {
            label = label[..300];
        }

        return Kind == PaymentKind.Receive
            ? [(BankAccountCode, Amount, 0m, label), (Invoice.ReceivableAccount, 0m, Amount, label)]
            : [(Invoice.PayableAccount, Amount, 0m, label), (BankAccountCode, 0m, Amount, label)];
    }
}

public interface IInvoiceRepository
{
    Task<Invoice?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Invoice>> ListAsync(Guid companyId, InvoiceKind? kind, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task<IReadOnlyList<Payment>> PaymentsAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task<Payment?> GetPaymentAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Payment>> PaymentsForInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Invoice>> ReturnsAgainstAsync(Guid invoiceId, CancellationToken cancellationToken);

    /// <summary>Every invoice and return of one party dated up to <paramref name="to"/>, any status.</summary>
    Task<IReadOnlyList<Invoice>> ForPartyAsync(Guid companyId, Guid partyId, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Every payment to or from one party dated up to <paramref name="to"/>, any status.</summary>
    Task<IReadOnlyList<Payment>> PaymentsForPartyAsync(Guid companyId, Guid partyId, DateOnly to, CancellationToken cancellationToken);
    /// <summary>
    /// The number of another purchase invoice (not a debit note, not cancelled; only submitted ones when <paramref name="submittedOnly"/>) from this
    /// supplier that carries the same supplier invoice number, ignoring case; null when there is none.
    /// </summary>
    Task<string?> SameSupplierInvoiceAsync(Guid companyId, Guid supplierId, string supplierInvoiceNumber, Guid? exceptId, bool submittedOnly, CancellationToken cancellationToken);

    /// <summary>What submitted purchase invoices of an order billed per item (debit notes negative), leaving out <paramref name="exceptId"/>.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> BilledAgainstOrderAsync(Guid companyId, string orderNumber, Guid? exceptId, CancellationToken cancellationToken);

    /// <summary>Submitted purchase invoices (not debit notes) with something still to pay, due on or before <paramref name="dueBy"/>.</summary>
    Task<IReadOnlyList<Invoice>> OpenPurchasesDueAsync(Guid companyId, DateOnly dueBy, CancellationToken cancellationToken);

    /// <summary>
    /// Loads the invoices for update, locking their rows until the transaction ends, so two payments of the same invoice wait for each other
    /// and the second sees what the first left outstanding. Call inside a transaction; missing ids are left out.
    /// </summary>
    Task<IReadOnlyList<Invoice>> LockAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    void Add(Invoice invoice);
    void Add(Payment payment);
}
