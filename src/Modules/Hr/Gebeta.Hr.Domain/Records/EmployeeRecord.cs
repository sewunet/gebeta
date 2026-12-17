using System.Text.RegularExpressions;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Domain.Records;

public enum MaritalStatus
{
    NeverMarried,
    Married,
    Divorced,
    Widowed,
}

/// <summary>An address the Ethiopian way: region, zone or sub-city, woreda, kebele, house number.</summary>
public sealed record EthiopianAddress(string? Region, string? SubCity, string? Woreda, string? Kebele, string? HouseNumber, string? Town);

public sealed record EmergencyContact(string Name, string Relationship, string Phone);

public sealed record Child(string Name, string Sex, DateOnly DateOfBirth);

/// <summary>One qualification: level, field, institution, the year completed, and whether HR has had it authenticated.</summary>
public sealed record Education(string Level, string Field, string Institution, int YearCompleted, decimal? Cgpa, bool Verified, string? VerifiedBy, DateOnly? VerifiedOn);

/// <summary>Work before joining: employer, position and dates.</summary>
public sealed record Experience(string Employer, string Position, DateOnly From, DateOnly To);

/// <summary>
/// The employee's personal record kept by HR (replaces the Employee custom fields for birthplace, address, mother and spouse, Fayda and pension numbers,
/// <c>children_information</c>, <c>qualification</c>, <c>education_program</c> and <c>institution</c>). Personal data under the Personal Data Protection
/// Proclamation 1321/2024: only what employment needs is kept, ethnicity is not, and every change shows in the employee's history.
/// </summary>
public sealed partial class EmployeeRecord : Entity, IAudited
{
    /// <summary>The youngest age at which someone is employed (Labour Proclamation 1156/2019, Art. 89).</summary>
    public const int MinimumAge = 15;

    /// <summary>Pensionable age for private and public employees (Proclamations 1267/2022 and 1268/2022; VERIFY).</summary>
    public const int RetirementAge = 60;

    public static readonly string[] Levels = ["Below grade 10", "Grade 10", "Grade 12", "TVET Level I", "TVET Level II", "TVET Level III", "TVET Level IV", "TVET Level V",
        "Diploma", "Degree", "Masters", "PhD"];

    private List<Child> _children = [];
    private List<Education> _education = [];
    private List<Experience> _experience = [];

    private EmployeeRecord()
    {
        Address = new EthiopianAddress(null, null, null, null, null, null);
        BirthPlace = new EthiopianAddress(null, null, null, null, null, null);
    }

    public Guid CompanyId { get; private set; }
    public Guid EmployeeId { get; private set; }
    Guid? IAudited.HistoryOwnerId => EmployeeId;

    public DateOnly? DateOfBirth { get; private set; }
    public EthiopianAddress BirthPlace { get; private set; }
    public string Nationality { get; private set; } = "Ethiopian";
    public MaritalStatus? MaritalStatus { get; private set; }
    public string? MotherName { get; private set; }
    public string? SpouseName { get; private set; }

    /// <summary>The Fayda national ID number.</summary>
    public string? FaydaNumber { get; private set; }

    /// <summary>The social security (pension) number.</summary>
    public string? PensionNumber { get; private set; }

    public string? Phone { get; private set; }
    public string? PersonalEmail { get; private set; }
    public EthiopianAddress Address { get; private set; }
    public EmergencyContact? Emergency { get; private set; }
    public IReadOnlyList<Child> Children => _children;
    public IReadOnlyList<Education> EducationHistory => _education;
    public IReadOnlyList<Experience> ExperienceHistory => _experience;

    public static EmployeeRecord For(Guid companyId, Guid employeeId) => new() { CompanyId = companyId, EmployeeId = employeeId };

    public DateOnly? RetiresOn => DateOfBirth?.AddYears(RetirementAge);

    public void ChangePersonal(DateOnly? dateOfBirth, DateOnly joined, EthiopianAddress? birthPlace, string? nationality, MaritalStatus? marital, string? mother, string? spouse,
        string? fayda, string? pension, DateOnly today)
    {
        if (dateOfBirth is { } dob && (dob > today || dob.AddYears(MinimumAge) > joined))
        {
            throw new DomainException("hr.record_birth", $"The date of birth makes the employee younger than {MinimumAge} on joining ({joined:yyyy-MM-dd}); no one younger is employed (Art. 89).");
        }

        var id = Digits(fayda);
        if (id is not null && id.Length is not (12 or 16))
        {
            throw new DomainException("hr.record_fayda", "A Fayda number has 12 digits (FIN) or 16 (FAN).");
        }

        if (marital is Records.MaritalStatus.NeverMarried or Records.MaritalStatus.Divorced && !string.IsNullOrWhiteSpace(spouse))
        {
            throw new DomainException("hr.record_spouse", "A spouse is named for someone married or widowed.");
        }

        (DateOfBirth, BirthPlace, Nationality, MaritalStatus, MotherName, SpouseName, FaydaNumber, PensionNumber) =
            (dateOfBirth, Clean(birthPlace), Text(nationality, 60) ?? "Ethiopian", marital, Text(mother, 140), Text(spouse, 140), id, Text(pension, 30));
    }

    /// <summary>Contact details: what employees may also keep up to date themselves.</summary>
    public void ChangeContact(string? phone, string? email, EthiopianAddress? address, EmergencyContact? emergency)
    {
        var p = NormalizePhone(phone);
        if (phone is not null && phone.Trim().Length > 0 && p is null)
        {
            throw new DomainException("hr.record_phone", "Give an Ethiopian mobile number: 09… or 07… (10 digits), or +2519… / +2517….");
        }

        if (!string.IsNullOrWhiteSpace(email) && (email.Trim().Length > 140 || !email.Contains('@', StringComparison.Ordinal)))
        {
            throw new DomainException("hr.record_email", "That email address is not valid.");
        }

        EmergencyContact? contact = null;
        if (emergency is not null && !string.IsNullOrWhiteSpace(emergency.Name))
        {
            var ep = NormalizePhone(emergency.Phone) ?? throw new DomainException("hr.record_phone", "Give the emergency contact's Ethiopian mobile number.");
            if (string.IsNullOrWhiteSpace(emergency.Relationship))
            {
                throw new DomainException("hr.record_emergency", "Say how the emergency contact is related to the employee.");
            }

            contact = new EmergencyContact(emergency.Name.Trim()[..Math.Min(emergency.Name.Trim().Length, 140)], emergency.Relationship.Trim()[..Math.Min(emergency.Relationship.Trim().Length, 60)], ep);
        }

        (Phone, PersonalEmail, Address, Emergency) = (p, Text(email, 140), Clean(address), contact);
    }

    public void ReplaceChildren(IReadOnlyList<Child> children, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (children.Count > 20 || children.Any(c => string.IsNullOrWhiteSpace(c.Name) || c.DateOfBirth > today || c.Sex is not ("Female" or "Male")))
        {
            throw new DomainException("hr.record_children", "Each child has a name, a sex (female or male) and a date of birth not in the future; at most 20.");
        }

        _children = children.Select(c => c with { Name = c.Name.Trim()[..Math.Min(c.Name.Trim().Length, 140)] }).OrderBy(c => c.DateOfBirth).ToList();
    }

    /// <summary>Replaces the education history; what HR had verified stays verified when it is unchanged.</summary>
    public void ReplaceEducation(IReadOnlyList<Education> education, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(education);
        if (education.Count > 20 || education.Any(e => !Levels.Contains(e.Level) || string.IsNullOrWhiteSpace(e.Institution) || e.YearCompleted < 1950 || e.YearCompleted > today.Year + 1
            || e.Cgpa is < 0 or > 4))
        {
            throw new DomainException("hr.record_education", $"Each qualification has a level ({string.Join(", ", Levels)}), an institution, the year completed and a CGPA of 0 to 4 if given.");
        }

        var list = education.Select(e => new Education(e.Level, (e.Field ?? string.Empty).Trim()[..Math.Min((e.Field ?? string.Empty).Trim().Length, 140)],
            e.Institution.Trim()[..Math.Min(e.Institution.Trim().Length, 200)], e.YearCompleted, e.Cgpa, false, null, null)).ToList();
        _education = list.Select(e => _education.FirstOrDefault(o => o.Verified && o with { Verified = false, VerifiedBy = null, VerifiedOn = null } == e) ?? e)
            .OrderBy(e => e.YearCompleted).ToList();
    }

    /// <summary>Records that the credential was authenticated (with the issuing institution or the Education and Training Authority).</summary>
    public void Verify(int index, string by, DateOnly on)
    {
        if (index < 0 || index >= _education.Count)
        {
            throw new DomainException("hr.record_education", "That qualification is not on the record.");
        }

        _education = _education.Select((e, i) => i == index ? e with { Verified = true, VerifiedBy = by, VerifiedOn = on } : e).ToList();
    }

    public void ReplaceExperience(IReadOnlyList<Experience> experience, DateOnly joined)
    {
        ArgumentNullException.ThrowIfNull(experience);
        if (experience.Count > 30 || experience.Any(x => string.IsNullOrWhiteSpace(x.Employer) || string.IsNullOrWhiteSpace(x.Position) || x.To < x.From || x.To > joined))
        {
            throw new DomainException("hr.record_experience", $"Each earlier job has an employer, a position, and dates that end on or before joining ({joined:yyyy-MM-dd}).");
        }

        _experience = experience.Select(x => x with { Employer = x.Employer.Trim()[..Math.Min(x.Employer.Trim().Length, 200)], Position = x.Position.Trim()[..Math.Min(x.Position.Trim().Length, 140)] })
            .OrderBy(x => x.From).ToList();
    }

    /// <summary>Years of work before joining, overlapping jobs counted once.</summary>
    public decimal PriorYears()
    {
        var days = 0;
        DateOnly? until = null;
        foreach (var x in _experience.OrderBy(x => x.From))
        {
            var from = until is { } u && x.From <= u ? u.AddDays(1) : x.From;
            if (x.To >= from)
            {
                days += x.To.DayNumber - from.DayNumber + 1;
            }

            until = until is { } v && v > x.To ? v : x.To;
        }

        return Math.Round(days / 365.25m, 1);
    }

    public string? HighestEducation => _education.OrderByDescending(e => Array.IndexOf(Levels, e.Level)).Select(e => e.Level).FirstOrDefault();

    /// <summary>An Ethiopian mobile number as 09XXXXXXXX or 07XXXXXXXX, or null when it is not one.</summary>
    public static string? NormalizePhone(string? phone)
    {
        var d = Digits(phone);
        if (d is null)
        {
            return null;
        }

        if (d.StartsWith("251", StringComparison.Ordinal) && d.Length == 12)
        {
            d = "0" + d[3..];
        }
        else if (d.Length == 9 && d[0] is '9' or '7')
        {
            d = "0" + d;
        }

        return MobilePattern().IsMatch(d) ? d : null;
    }

    private static string? Digits(string? s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return null;
        }

        var d = new string(s.Where(char.IsAsciiDigit).ToArray());
        return d.Length == 0 ? null : d;
    }

    private static string? Text(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];

    private static EthiopianAddress Clean(EthiopianAddress? a) => a is null
        ? new EthiopianAddress(null, null, null, null, null, null)
        : new EthiopianAddress(Text(a.Region, 60), Text(a.SubCity, 100), Text(a.Woreda, 30), Text(a.Kebele, 30), Text(a.HouseNumber, 30), Text(a.Town, 100));

    [GeneratedRegex("^0[79][0-9]{8}$")]
    private static partial Regex MobilePattern();
}

public interface IEmployeeRecordRepository
{
    Task<EmployeeRecord?> GetAsync(Guid employeeId, CancellationToken cancellationToken);
    Task<IReadOnlyList<EmployeeRecord>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(EmployeeRecord record);
}
