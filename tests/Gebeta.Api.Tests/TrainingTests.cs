using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>A plan line approved, a training delivered against it (a department joined, results, completion, evaluation, impact), and an education commitment repaid in proportion.</summary>
public class TrainingTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_planned_training_is_delivered_and_a_commitment_is_repaid_in_proportion()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Training PLC", Ct);
        var id = company.Id;
        async Task<EmployeeDto> Hire(string first, string department)
        {
            var e = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"), new { companyId = id, firstName = first, fatherName = "Tesfaye", gender = "Female", dateOfJoining = "2023-07-08" }, Ct));
            await OkAsync<EmployeeJobDto>(await admin.PostAsJsonAsync(U($"/api/hr/employees/{e.Id}/jobs"), new { fromDate = "2023-07-08", designation = "Operator", department, reason = "Hire" }, Ct));
            return e;
        }

        var almaz = await Hire("Almaz", "Quality control");
        var bethel = await Hire("Bethel", "Quality control");
        var chaltu = await Hire("Chaltu", "Stores");

        object Line(int[] months) => new
        {
            subject = "Food safety (HACCP)", kind = "External", provider = "Ethiopian Conformity Assessment Enterprise", location = "Addis Ababa", priority = "High",
            skillGap = "No one in quality control is trained on HACCP", expectedOutcome = "HACCP plan in place for the pasta line", plannedCost = 60_000m,
            femaleTrainees = 3, maleTrainees = 2, months, departments = new[] { "Quality control" },
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/hr/training-plans"), new { companyId = id, fiscalYear = 2019, plan = Line([]) }, Ct)).StatusCode);
        var plan = await OkAsync<TrainingPlanDto>(await admin.PostAsJsonAsync(U("/api/hr/training-plans"), new { companyId = id, fiscalYear = 2019, plan = Line([2, 3]) }, Ct));

        object Training(Guid? planId) => new
        {
            companyId = id, title = "HACCP for quality staff", kind = "External", planId, provider = "ECAE", location = "Addis Ababa",
            startDate = "2026-10-12", endDate = "2026-10-17", cost = 48_000m, employeeIds = new[] { chaltu.Id }, departments = new[] { "Quality control" },
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/hr/trainings"), Training(plan.Id), Ct)).StatusCode); // the plan line is not approved
        await OkAsync<TrainingPlanDto>(await admin.PostAsync(U($"/api/hr/training-plans/{plan.Id}/approve"), null, Ct));
        var t = await OkAsync<TrainingEventDto>(await admin.PostAsJsonAsync(U("/api/hr/trainings"), Training(plan.Id), Ct));
        Assert.Equal(("TRN-2019-00001", 6, 3, "Scheduled"), (t.Number, t.Days, t.ParticipantCount, t.State)); // Monday to Saturday; the department's two and Chaltu

        async Task<HttpResponseMessage> Result(EmployeeDto e, int days, string result, decimal? score) => await admin.PutAsJsonAsync(U($"/api/hr/trainings/{t.Id}/trainees/{e.Id}/result"),
            new { daysPresent = days, result, score, certificate = result == "Passed" ? $"ECAE-{e.Number}" : null }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, (await Result(almaz, 7, "Passed", 80m)).StatusCode); // more days than the training has
        await OkAsync<TrainingEventDto>(await Result(almaz, 6, "Passed", 86m));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/hr/trainings/{t.Id}/complete"), null, Ct)).StatusCode); // Bethel and Chaltu have no result
        await OkAsync<TrainingEventDto>(await Result(bethel, 5, "Failed", 48m));
        await OkAsync<TrainingEventDto>(await Result(chaltu, 0, "Absent", null));
        t = await OkAsync<TrainingEventDto>(await admin.PostAsync(U($"/api/hr/trainings/{t.Id}/complete"), null, Ct));
        Assert.Equal(("Completed", 1), (t.State, t.Passed));

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/hr/trainings/{t.Id}/trainees/{chaltu.Id}/evaluation"), new { rating = 4 }, Ct)).StatusCode); // absent
        await OkAsync<TrainingEventDto>(await admin.PutAsJsonAsync(U($"/api/hr/trainings/{t.Id}/trainees/{almaz.Id}/evaluation"), new { rating = 5, note = "Practical and clear" }, Ct));
        await OkAsync<TrainingEventDto>(await admin.PutAsJsonAsync(U($"/api/hr/trainings/{t.Id}/trainees/{bethel.Id}/evaluation"), new { rating = 4 }, Ct));
        t = await OkAsync<TrainingEventDto>(await admin.PutAsJsonAsync(U($"/api/hr/trainings/{t.Id}/trainees/{almaz.Id}/impact"), new { rating = 4, note = "Wrote the HACCP plan for the pasta line" }, Ct));
        Assert.Equal((4.5m, 4m), (t.AverageFeedback, t.AverageImpact));

        var line = Assert.Single(await OkAsync<List<TrainingPlanDto>>(await admin.GetAsync(U($"/api/hr/training-plans?companyId={id}&fiscalYear=2019"), Ct)));
        Assert.Equal((1, 2, 48_000m), (line.TrainingsDelivered, line.Trained, line.ActualCost));

        // Education commitment: 120,000 birr for a degree ending 2025-07-07, 24 months' service owed; leaving now repays the months not served.
        object Commitment(params string[] witnesses) => new
        {
            employeeId = almaz.Id, program = "BSc in Food Engineering", institution = "Addis Ababa Science and Technology University", level = "Degree", startDate = "2021-10-11",
            endDate = "2025-07-07", cost = 120_000m, serviceMonths = 24,
            guarantor = new { fullName = "Tesfaye Bekele", phone = "0911000000", subCity = "Bole", woreda = "03", kebele = "05", houseNumber = "1234", workplace = "Ethio Telecom", monthlySalary = 18_000m },
            witnesses, employeeObligation = "Serve the company 24 months after graduating", companyObligation = "Pay tuition and full salary during study",
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/hr/training-commitments"), Commitment("Abebe Kebede"), Ct)).StatusCode); // two witnesses
        var c = await OkAsync<TrainingCommitmentDto>(await admin.PostAsJsonAsync(U("/api/hr/training-commitments"), Commitment("Abebe Kebede", "Hana Girma"), Ct));
        Assert.Equal(0m, c.OutstandingToday); // nothing owed until approved
        c = await OkAsync<TrainingCommitmentDto>(await admin.PostAsJsonAsync(U($"/api/hr/training-commitments/{c.Id}/approve"), new { }, Ct));
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);
        var served = Math.Clamp(((today.Year - 2025) * 12) + today.Month - 7 - (today.Day < 7 ? 1 : 0), 0, 24);
        Assert.Equal((served, new DateOnly(2027, 7, 7)), (c.MonthsServed, c.ServiceEnds));
        Assert.Equal(Math.Round(120_000m * (24 - served) / 24, 2), c.OutstandingToday);

        var history = await OkAsync<EmployeeTrainingDto>(await admin.GetAsync(U($"/api/hr/employees/{almaz.Id}/training"), Ct));
        var mine = Assert.Single(history.Trainings);
        Assert.Equal(("Passed", $"ECAE-{almaz.Number}"), (Assert.Single(mine.Participants).Result, mine.Participants[0].Certificate));
        Assert.Equal(c.OutstandingToday, history.OutstandingToday);
    }
}
