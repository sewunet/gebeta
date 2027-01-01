using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Domain;

public enum MemberStatus
{
    Active,

    /// <summary>Left the society or the institution: every account closed and no loan open.</summary>
    Exited,
}

/// <summary>
/// A member of a SACCO or a client of an MFI: the person who saves and borrows. Named the Ethiopian way (own, father's and grandfather's name), with the
/// national ID (Fayda) and the branch (a Core cost centre) that serves them; an MFI's solidarity group and a SACCO member's employer, for salary deductions,
/// are kept when there is one.
/// </summary>
public sealed class Member : Entity, IAudited
{
    private Member()
    {
        Number = string.Empty;
        FirstName = string.Empty;
        FatherName = string.Empty;
        BranchName = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Number { get; private set; }
    public string FirstName { get; private set; }
    public string FatherName { get; private set; }
    public string? GrandfatherName { get; private set; }
    public string FullName => string.Join(' ', new[] { FirstName, FatherName, GrandfatherName }.Where(n => !string.IsNullOrWhiteSpace(n)));
    public string Gender { get; private set; } = "Female";
    public DateOnly? DateOfBirth { get; private set; }
    public string? Phone { get; private set; }

    /// <summary>The Fayda national ID number, or a kebele ID number.</summary>
    public string? NationalId { get; private set; }

    /// <summary>Region, zone, woreda and kebele, as written.</summary>
    public string? Address { get; private set; }

    public Guid BranchId { get; private set; }
    public string BranchName { get; private set; }
    public DateOnly JoinedOn { get; private set; }
    public MemberStatus Status { get; private set; }
    public DateOnly? ExitedOn { get; private set; }

    /// <summary>SACCO members: the employer that deducts their savings and repayments from salary.</summary>
    public string? Employer { get; private set; }

    /// <summary>MFI clients: the solidarity group whose members guarantee each other.</summary>
    public string? GroupName { get; private set; }

    public string? Remark { get; private set; }

    /// <summary>The language of the text messages sent to them: am (Amharic, the default) or en.</summary>
    public string Language { get; private set; } = "am";

    /// <summary>Shares held in the society (the sum of their share transactions).</summary>
    public int Shares { get; private set; }

    public static Member Create(Guid companyId, string number, MemberDetails details)
    {
        if (companyId == Guid.Empty)
        {
            throw new DomainException("microfinance.company", "A member belongs to a company.");
        }

        var member = new Member { CompanyId = companyId, Number = Text.Required(number, 30, "the member number"), Status = MemberStatus.Active };
        member.Apply(details);
        return member;
    }

    public void Update(MemberDetails details) => Apply(details);

    /// <summary>The member leaves: the handler has checked that every account is closed and no loan is open or guaranteed.</summary>
    public void Exit(DateOnly on)
    {
        if (Status == MemberStatus.Exited)
        {
            throw new DomainException("microfinance.member_exited", $"{Number} has already left.");
        }

        if (Shares != 0)
        {
            throw new DomainException("microfinance.shares_held", $"Redeem the {Shares} shares {FullName} holds before they leave.");
        }

        if (on < JoinedOn)
        {
            throw new DomainException("microfinance.exit_date", "A member cannot leave before joining.");
        }

        Status = MemberStatus.Exited;
        ExitedOn = on;
    }

    public void SharesChanged(int delta)
    {
        if (Shares + delta < 0)
        {
            throw new DomainException("microfinance.shares_held", $"{FullName} holds {Shares} shares.");
        }

        Shares += delta;
    }

    public void EnsureActive()
    {
        if (Status != MemberStatus.Active)
        {
            throw new DomainException("microfinance.member_not_active", $"{FullName} ({Number}) has left; nothing new can be opened for them.");
        }
    }

    private void Apply(MemberDetails d)
    {
        ArgumentNullException.ThrowIfNull(d);
        FirstName = Text.Required(d.FirstName, 60, "the member's name");
        FatherName = Text.Required(d.FatherName, 60, "the father's name");
        GrandfatherName = Text.Optional(d.GrandfatherName, 60);
        Gender = d.Gender is "Male" or "Female" ? d.Gender : throw new DomainException("microfinance.gender", "Gender is Male or Female.");
        if (d.DateOfBirth is { } born && born.AddYears(18) > d.JoinedOn)
        {
            throw new DomainException("microfinance.age", "A member must be 18 or older on joining.");
        }

        DateOfBirth = d.DateOfBirth;
        Phone = Text.Optional(d.Phone, 20);
        NationalId = Text.Optional(d.NationalId, 30);
        Address = Text.Optional(d.Address, 200);
        if (d.BranchId == Guid.Empty)
        {
            throw new DomainException("microfinance.branch", "Choose the branch that serves the member.");
        }

        BranchId = d.BranchId;
        BranchName = Text.Required(d.BranchName, 140, "the branch");
        if (ExitedOn is { } exited && d.JoinedOn > exited)
        {
            throw new DomainException("microfinance.joined", "The joining date must be before the member left.");
        }

        JoinedOn = d.JoinedOn;
        Employer = Text.Optional(d.Employer, 140);
        GroupName = Text.Optional(d.GroupName, 80);
        Remark = Text.Optional(d.Remark, 500);
        Language = d.Language is null or "" ? Language : d.Language is "am" or "en" ? d.Language : throw new DomainException("microfinance.language", "Text messages go in Amharic (am) or English (en).");
    }
}

public sealed record MemberDetails(string FirstName, string FatherName, string? GrandfatherName, string Gender, DateOnly? DateOfBirth, string? Phone, string? NationalId,
    string? Address, Guid BranchId, string BranchName, DateOnly JoinedOn, string? Employer, string? GroupName, string? Remark, string? Language = null);

/// <summary>Trimming and length checks shared by the module's records.</summary>
public static class Text
{
    public static string Required(string? value, int max, string what)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            throw new DomainException("microfinance.required", $"Give {what}.");
        }

        return text.Length <= max ? text : throw new DomainException("microfinance.too_long", $"{char.ToUpperInvariant(what[0])}{what[1..]} is longer than {max} characters.");
    }

    public static string? Optional(string? value, int max)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return text.Length <= max ? text : throw new DomainException("microfinance.too_long", $"'{text[..Math.Min(20, text.Length)]}…' is longer than {max} characters.");
    }

    public static decimal Money(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
