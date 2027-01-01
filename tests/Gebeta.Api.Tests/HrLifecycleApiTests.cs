using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The document life cycle in HR (step 137): leave, guarantees, separations, discipline, vacancies, promotions, trainings, appraisals, claims and advances.</summary>
public class HrLifecycleApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task<string> RefusedAsync(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    [Fact]
    public async Task Hr_documents_are_edited_deleted_cancelled_and_amended()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = (await admin.NewCompanyAsync("HR Life", Ct)).Id;
        (await admin.PostAsync(U($"/api/accounting/companies/{company}/chart"), null, Ct)).EnsureSuccessStatusCode();
        async Task<EmployeeDto> Hire(string first, string father) => await OkAsync<EmployeeDto>(admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = company, firstName = first, fatherName = father, gender = "Female", dateOfJoining = "2022-07-08", department = "Finance", designation = "Cashier" }, Ct));
        var almaz = await Hire("Almaz", "Bekele");
        var witness = await Hire("Hana", "Tesfaye");
        Task<HttpResponseMessage> Post(string path) => admin.PostAsync(U(path), null, Ct);
        async Task Deleted(string path)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U(path), Ct)).StatusCode);
        }

        // Leave: the draft is moved to other dates (it does not overlap itself), approved, cancelled and applied for again under a new number.
        object Leave(string from, string to, Guid? amendedFromId = null) => new { employeeId = almaz.Id, type = "Sick", fromDate = from, toDate = to, reason = "Flu", amendedFromId };
        var leave = await OkAsync<LeaveApplicationDto>(admin.PostAsJsonAsync(U("/api/hr/leave-applications"), Leave("2026-11-02", "2026-11-04"), Ct));
        var moved = await OkAsync<LeaveApplicationDto>(admin.PutAsJsonAsync(U($"/api/hr/leave-applications/{leave.Id}"), Leave("2026-11-03", "2026-11-05"), Ct));
        Assert.Equal((leave.Number, new DateOnly(2026, 11, 3)), (moved.Number, moved.FromDate));
        var spare = await OkAsync<LeaveApplicationDto>(admin.PostAsJsonAsync(U("/api/hr/leave-applications"), Leave("2026-11-20", "2026-11-20"), Ct));
        await Deleted($"/api/hr/leave-applications/{spare.Id}");
        await OkAsync<LeaveApplicationDto>(Post($"/api/hr/leave-applications/{leave.Id}/approve"));
        Assert.Contains("only a draft is edited", await RefusedAsync(admin.PutAsJsonAsync(U($"/api/hr/leave-applications/{leave.Id}"), Leave("2026-11-03", "2026-11-06"), Ct)),
            StringComparison.Ordinal);
        await OkAsync<LeaveApplicationDto>(Post($"/api/hr/leave-applications/{leave.Id}/cancel"));
        var again = await OkAsync<LeaveApplicationDto>(admin.PostAsJsonAsync(U("/api/hr/leave-applications"), Leave("2026-11-03", "2026-11-04", leave.Id), Ct));
        Assert.Equal((leave.Number, "Draft"), (again.AmendedFromNumber, again.Status));
        var leaves = (await admin.GetFromJsonAsync<List<LeaveApplicationDto>>(U($"/api/hr/leave-applications?companyId={company}&from=2026-11-01&to=2026-11-30"), Ct))!;
        Assert.Equal(again.Number, leaves.Single(l => l.Id == leave.Id).AmendedByNumber);

        // Guarantee: the guarantor (kept in the guarantee's own row) is changed on the draft; submitted, cancelled and recorded again.
        object Guarantee(string guarantor, Guid? amendedFromId = null) => new
        {
            employeeId = almaz.Id, kind = "OfEmployee", date = "2026-11-03", amendedFromId,
            guarantor = new { fullName = guarantor, dateOfBirth = "1980-02-01", subCity = "Kirkos", woreda = "08", houseNumber = "1123", placeOfWork = "Ethio Telecom", monthlyIncome = 18_000m },
            witnesses = new[] { new { employeeId = witness.Id } },
        };
        var guarantee = await OkAsync<EmployeeGuaranteeDto>(admin.PostAsJsonAsync(U("/api/hr/guarantees"), Guarantee("Almaz Kebede"), Ct));
        var regarantor = await OkAsync<EmployeeGuaranteeDto>(admin.PutAsJsonAsync(U($"/api/hr/guarantees/{guarantee.Id}"), Guarantee("Tigist Kebede"), Ct));
        Assert.Equal(("Tigist Kebede", guarantee.Number), (regarantor.Guarantor!.FullName, regarantor.Number));
        await OkAsync<EmployeeGuaranteeDto>(Post($"/api/hr/guarantees/{guarantee.Id}/submit"));
        await OkAsync<EmployeeGuaranteeDto>(Post($"/api/hr/guarantees/{guarantee.Id}/cancel"));
        var reguaranteed = await OkAsync<EmployeeGuaranteeDto>(admin.PostAsJsonAsync(U("/api/hr/guarantees"), Guarantee("Tigist Kebede Alemu", guarantee.Id), Ct));
        Assert.Equal(guarantee.Number, reguaranteed.AmendedFromNumber);

        // Disciplinary action: edited as a draft, submitted, cancelled and amended.
        var warning = await OkAsync<DisciplinaryActionTypeDto>(admin.PostAsJsonAsync(U("/api/hr/disciplinary-types"),
            new { companyId = company, type = new { name = "Written warning", kind = "WrittenWarning", validityMonths = 12 } }, Ct));
        object Measure(string description, Guid? amendedFromId = null) => new
        {
            employeeId = almaz.Id, typeId = warning.Id, date = "2026-11-10", incidentDate = "2026-11-09", knownOn = "2026-11-09", description, amendedFromId,
        };
        var measure = await OkAsync<DisciplinaryActionDto>(admin.PostAsJsonAsync(U("/api/hr/disciplinary-actions"), Measure("Late"), Ct));
        Assert.Equal("Late three times", (await OkAsync<DisciplinaryActionDto>(admin.PutAsJsonAsync(U($"/api/hr/disciplinary-actions/{measure.Id}"), Measure("Late three times"), Ct))).Description);
        await OkAsync<DisciplinaryActionDto>(Post($"/api/hr/disciplinary-actions/{measure.Id}/submit"));
        await OkAsync<DisciplinaryActionDto>(Post($"/api/hr/disciplinary-actions/{measure.Id}/cancel"));
        Assert.Equal(measure.Number, (await OkAsync<DisciplinaryActionDto>(admin.PostAsJsonAsync(U("/api/hr/disciplinary-actions"), Measure("Late twice", measure.Id), Ct))).AmendedFromNumber);

        // Vacancy: a draft is deleted, never withdrawn; an announced one withdrawn is cancelled, and announced again under a new number.
        object Vacancy(int positions, Guid? amendedFromId = null) => new
        {
            companyId = company, date = "2026-11-02", designation = "Head cashier", department = "Finance", positions, closingDate = "2026-12-31", passMark = 60m, amendedFromId,
            criteria = new[] { new { name = "Written test", weight = 60m }, new { name = "Interview", weight = 40m } },
        };
        var vacancy = await OkAsync<VacancyDto>(admin.PostAsJsonAsync(U("/api/hr/vacancies"), Vacancy(1), Ct));
        Assert.Equal(2, (await OkAsync<VacancyDto>(admin.PutAsJsonAsync(U($"/api/hr/vacancies/{vacancy.Id}"), Vacancy(2), Ct))).Positions);
        Assert.Contains("delete it instead", await RefusedAsync(Post($"/api/hr/vacancies/{vacancy.Id}/cancel")), StringComparison.Ordinal);
        await OkAsync<VacancyDto>(Post($"/api/hr/vacancies/{vacancy.Id}/open"));
        var withdrawn = await OkAsync<VacancyDto>(Post($"/api/hr/vacancies/{vacancy.Id}/cancel"));
        Assert.Equal(("Cancelled", "Cancelled"), (withdrawn.State, withdrawn.Status));
        var reannounced = await OkAsync<VacancyDto>(admin.PostAsJsonAsync(U("/api/hr/vacancies"), Vacancy(1, vacancy.Id), Ct));
        Assert.Equal(vacancy.Number, reannounced.AmendedFromNumber);
        Assert.Equal(reannounced.Number, (await OkAsync<VacancyDto>(admin.GetAsync(U($"/api/hr/vacancies/{vacancy.Id}"), Ct))).AmendedByNumber);

        // Promotion or transfer: a draft is edited and deleted; there is no cancelling an approved one (it is in the job history).
        object Transfer(string department) => new
        {
            companyId = company, kind = "Transfer", effectiveDate = "2026-11-15", reason = "Branch opened", employeeIds = new[] { witness.Id },
            toDesignation = "Cashier", toDepartment = department, toLocation = (string?)null, toGradeId = (Guid?)null, toStep = (int?)null, costCenterId = (Guid?)null,
        };
        var transfer = await OkAsync<JobChangeDto>(admin.PostAsJsonAsync(U("/api/hr/job-changes"), Transfer("Sales"), Ct));
        Assert.Equal("Stores", (await OkAsync<JobChangeDto>(admin.PutAsJsonAsync(U($"/api/hr/job-changes/{transfer.Id}"), Transfer("Stores"), Ct))).Lines[0].ToDepartment);
        await Deleted($"/api/hr/job-changes/{transfer.Id}");

        // Training: a scheduled one is still a draft: edited, or deleted (not cancelled).
        object Training(string title) => new
        {
            companyId = company, title, kind = "Internal", startDate = "2026-12-07", endDate = "2026-12-08", cost = 0m, employeeIds = new[] { almaz.Id },
        };
        var training = await OkAsync<TrainingEventDto>(admin.PostAsJsonAsync(U("/api/hr/trainings"), Training("Cash handling"), Ct));
        Assert.Equal("Cash handling and fraud", (await OkAsync<TrainingEventDto>(admin.PutAsJsonAsync(U($"/api/hr/trainings/{training.Id}"), Training("Cash handling and fraud"), Ct))).Title);
        Assert.Contains("delete it instead", await RefusedAsync(Post($"/api/hr/trainings/{training.Id}/cancel")), StringComparison.Ordinal);
        await Deleted($"/api/hr/trainings/{training.Id}");

        // Appraisal: the open draft is moved to another period (it does not overlap itself), then deleted.
        var template = await OkAsync<AppraisalTemplateDto>(admin.PostAsJsonAsync(U("/api/hr/appraisal-templates"), new
        {
            companyId = company, template = new { name = "Office staff", criteria = new[] { new { name = "Quality of work", weight = 60m }, new { name = "Attendance", weight = 40m } } },
        }, Ct));
        var appraisal = await OkAsync<AppraisalDto>(admin.PostAsJsonAsync(U("/api/hr/appraisals"),
            new { employeeId = almaz.Id, templateId = template.Id, periodFrom = "2026-07-08", periodTo = "2027-01-07" }, Ct));
        var moved2 = await OkAsync<AppraisalDto>(admin.PutAsJsonAsync(U($"/api/hr/appraisals/{appraisal.Id}"),
            new { employeeId = almaz.Id, templateId = template.Id, periodFrom = "2026-08-01", periodTo = "2027-01-31" }, Ct));
        Assert.Equal(new DateOnly(2026, 8, 1), moved2.PeriodFrom);
        await Deleted($"/api/hr/appraisals/{appraisal.Id}");

        // Separation: the draft's last day changes; submitted, cancelled and started again under a new number.
        object Separation(string lastDay, Guid? amendedFromId = null) => new
        {
            employeeId = witness.Id, noticeDate = "2026-11-01", reason = "Resignation", lastWorkingDay = lastDay, monthlyWage = 9_000m, amendedFromId,
        };
        var separation = await OkAsync<SeparationDto>(admin.PostAsJsonAsync(U("/api/hr/separations"), Separation("2026-11-30"), Ct));
        Assert.Equal(new DateOnly(2026, 12, 15), (await OkAsync<SeparationDto>(admin.PutAsJsonAsync(U($"/api/hr/separations/{separation.Id}"), Separation("2026-12-15"), Ct))).LastWorkingDay);
        await OkAsync<SeparationDto>(Post($"/api/hr/separations/{separation.Id}/submit"));
        await OkAsync<SeparationDto>(Post($"/api/hr/separations/{separation.Id}/cancel"));
        Assert.Equal(separation.Number, (await OkAsync<SeparationDto>(admin.PostAsJsonAsync(U("/api/hr/separations"), Separation("2026-12-31", separation.Id), Ct))).AmendedFromNumber);

        // Expense claim: the draft's amount changes within the month's limit (it does not count against itself); submitted, cancelled and claimed again.
        var grade = await OkAsync<PerDiemGradeDto>(admin.PostAsJsonAsync(U("/api/hr/per-diem-grades"),
            new { companyId = company, grade = new { code = "O-5", name = "Officer 5", dailyRate = 600m, bedLimitPerNight = 800m, monthlyExpenseLimit = 3_000m } }, Ct));
        await OkAsync<EmployeeGradeDto>(admin.PutAsJsonAsync(U($"/api/hr/employees/{almaz.Id}/per-diem-grade"), new { gradeId = grade.Id }, Ct));
        object Expense(decimal amount, Guid? amendedFromId = null) => new { employeeId = almaz.Id, kind = "Expense", date = "2026-11-12", purpose = "Taxi to the bank", amount, amendedFromId };
        var claim = await OkAsync<PerDiemClaimDto>(admin.PostAsJsonAsync(U("/api/hr/claims"), Expense(2_000m), Ct));
        Assert.Equal(2_800m, (await OkAsync<PerDiemClaimDto>(admin.PutAsJsonAsync(U($"/api/hr/claims/{claim.Id}"), Expense(2_800m), Ct))).Total);
        await OkAsync<PerDiemClaimDto>(Post($"/api/hr/claims/{claim.Id}/submit"));
        await OkAsync<PerDiemClaimDto>(Post($"/api/hr/claims/{claim.Id}/cancel"));
        var reclaimed = await OkAsync<PerDiemClaimDto>(admin.PostAsJsonAsync(U("/api/hr/claims"), Expense(2_500m, claim.Id), Ct));
        Assert.Equal(claim.Number, reclaimed.AmendedFromNumber);

        // Advance: edited, submitted, cancelled and requested again.
        object Advance(decimal amount, Guid? amendedFromId = null) => new { employeeId = almaz.Id, date = "2026-11-10", purpose = "Field trip to Wonji", amount, settleBy = "2026-12-31", amendedFromId };
        var advance = await OkAsync<EmployeeAdvanceDto>(admin.PostAsJsonAsync(U("/api/hr/advances"), Advance(4_000m), Ct));
        Assert.Equal(5_000m, (await OkAsync<EmployeeAdvanceDto>(admin.PutAsJsonAsync(U($"/api/hr/advances/{advance.Id}"), Advance(5_000m), Ct))).Amount);
        await OkAsync<EmployeeAdvanceDto>(Post($"/api/hr/advances/{advance.Id}/submit"));
        await OkAsync<EmployeeAdvanceDto>(Post($"/api/hr/advances/{advance.Id}/cancel"));
        var readvanced = await OkAsync<EmployeeAdvanceDto>(admin.PostAsJsonAsync(U("/api/hr/advances"), Advance(4_500m, advance.Id), Ct));
        Assert.Equal(advance.Number, readvanced.AmendedFromNumber);
        Assert.Equal(readvanced.Number, (await OkAsync<EmployeeAdvanceDto>(admin.GetAsync(U($"/api/hr/advances/{advance.Id}"), Ct))).AmendedByNumber);
    }
}
