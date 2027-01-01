using System.Globalization;
using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Microfinance.Domain;

public enum ReminderKind
{
    /// <summary>Sent the settings' number of days before an instalment falls due.</summary>
    DueSoon,

    /// <summary>The day after an instalment fell due and was not paid.</summary>
    Overdue,

    /// <summary>A week after it fell due, still not paid.</summary>
    LongOverdue,
}

public enum SmsStatus
{
    Sent,
    Failed,

    /// <summary>No text-message gateway is set up: the message is kept here but went nowhere.</summary>
    NotSent,
}

/// <summary>
/// A text message to a member about an instalment, kept as a log. One of each kind is sent for an instalment, so a member is reminded once before it falls
/// due and at most twice after.
/// </summary>
public sealed class SmsMessage : Entity, IAudited
{
    private SmsMessage()
    {
        MemberName = string.Empty;
        Phone = string.Empty;
        LoanNumber = string.Empty;
        Text = string.Empty;
        Language = "am";
    }

    public Guid CompanyId { get; private set; }
    public Guid MemberId { get; private set; }
    public string MemberName { get; private set; }
    public string Phone { get; private set; }
    public Guid LoanId { get; private set; }
    public string LoanNumber { get; private set; }
    public int InstallmentNumber { get; private set; }
    public DateOnly DueOn { get; private set; }
    public decimal Amount { get; private set; }
    public ReminderKind Kind { get; private set; }
    public string Language { get; private set; }
    public string Text { get; private set; }
    public SmsStatus Status { get; private set; }
    public string? Error { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }

    public static SmsMessage For(Loan loan, Member member, LoanInstallment installment, ReminderKind kind, string? signature)
    {
        ArgumentNullException.ThrowIfNull(loan);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(installment);
        var language = member.Language;
        return new SmsMessage
        {
            CompanyId = loan.CompanyId, MemberId = member.Id, MemberName = member.FullName, Phone = Reminders.Msisdn(member.Phone)
                ?? throw new DomainException("microfinance.phone", $"{member.FullName} has no mobile number."),
            LoanId = loan.Id, LoanNumber = loan.Name!, InstallmentNumber = installment.Number, DueOn = installment.DueOn, Amount = installment.Left, Kind = kind,
            Language = language, Text = Reminders.Text(kind, language, member.FirstName, loan.Name!, installment.Left, installment.DueOn, signature),
        };
    }

    public void Delivered(SmsStatus status, string? error, DateTimeOffset at)
    {
        Status = status;
        Error = error is { Length: > 300 } ? error[..300] : error;
        SentAt = at;
    }
}

/// <summary>The words of a reminder, in Amharic with the Ethiopian date or in English, and the mobile number in the form a gateway takes (2519…).</summary>
public static class Reminders
{
    public static string Text(ReminderKind kind, string language, string firstName, string loanNumber, decimal amount, DateOnly dueOn, string? signature)
    {
        var date = EthiopianDate.FromGregorian(dueOn);
        var birr = amount.ToString("N2", CultureInfo.InvariantCulture);
        var text = language == "en"
            ? kind switch
            {
                ReminderKind.DueSoon => $"Dear {firstName}, your loan {loanNumber} instalment of {birr} birr is due on {date.ToLongString()} ({dueOn:dd/MM/yyyy}).",
                ReminderKind.Overdue => $"Dear {firstName}, your loan {loanNumber} instalment of {birr} birr was due on {date.ToLongString()}. Please pay it now.",
                _ => $"Dear {firstName}, your loan {loanNumber} instalment of {birr} birr due on {date.ToLongString()} is a week late. A penalty may apply; please pay or call your branch.",
            }
            : kind switch
            {
                ReminderKind.DueSoon => $"ውድ {firstName}፣ የብድር {loanNumber} ክፍያዎ {birr} ብር {date.ToLongString(amharic: true)} ይደርሳል።",
                ReminderKind.Overdue => $"ውድ {firstName}፣ የብድር {loanNumber} ክፍያዎ {birr} ብር {date.ToLongString(amharic: true)} ደርሶ አልተከፈለም። እባክዎ አሁን ይክፈሉ።",
                _ => $"ውድ {firstName}፣ {date.ToLongString(amharic: true)} የደረሰው የብድር {loanNumber} ክፍያዎ {birr} ብር አንድ ሳምንት ዘግይቷል። ቅጣት ሊጣል ይችላል፤ እባክዎ ይክፈሉ ወይም ቅርንጫፍዎን ያነጋግሩ።",
            };
        return signature is { Length: > 0 } s ? $"{text} - {s}" : text;
    }

    /// <summary>An Ethiopian mobile number as 2519XXXXXXXX or 2517XXXXXXXX (Ethio telecom, Safaricom), or null when it is not one.</summary>
    public static string? Msisdn(string? phone)
    {
        if (phone is null)
        {
            return null;
        }

        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("251", StringComparison.Ordinal))
        {
            digits = digits[3..];
        }
        else if (digits.StartsWith('0'))
        {
            digits = digits[1..];
        }

        return digits.Length == 9 && digits[0] is '9' or '7' ? "251" + digits : null;
    }

    /// <summary>Which reminder an unpaid instalment is due for on <paramref name="today"/>, if any.</summary>
    public static ReminderKind? Due(DateOnly dueOn, DateOnly today, int daysBefore)
    {
        var late = today.DayNumber - dueOn.DayNumber;
        return late switch
        {
            >= 7 and < 30 => ReminderKind.LongOverdue,
            >= 1 and < 7 => ReminderKind.Overdue,
            <= 0 when -late <= daysBefore => ReminderKind.DueSoon,
            _ => null,
        };
    }
}
