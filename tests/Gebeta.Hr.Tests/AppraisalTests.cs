using Gebeta.Hr.Domain.Performance;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Tests;

public class AppraisalTests
{
    private static readonly Guid Company = Guid.CreateVersion7();

    private static AppraisalTemplate Template() => AppraisalTemplate.Create(Company, "Production staff",
        [new AppraisalCriterion("Output and quality", 50m), new AppraisalCriterion("Safety", 30m), new AppraisalCriterion("Teamwork", 20m)]);

    [Fact]
    public void Template_weights_add_up_to_100_and_criteria_are_unique() =>
        Assert.Throws<DomainException>(() => AppraisalTemplate.Create(Company, "Bad", [new AppraisalCriterion("Output", 60m), new AppraisalCriterion("Safety", 30m)]));

    [Fact]
    public void Self_assessment_then_review_scores_each_criterion_within_its_weight_and_gives_the_rating()
    {
        var a = Appraisal.Open(Company, Guid.CreateVersion7(), "Almaz", Template(), new DateOnly(2027, 1, 10), new DateOnly(2026, 7, 8), new DateOnly(2027, 1, 7), "kebede");
        Assert.Throws<DomainException>(() => a.AssessSelf(new Dictionary<string, decimal> { ["Output and quality"] = 55m, ["Safety"] = 30m, ["Teamwork"] = 20m }, null,
            DateTimeOffset.UtcNow)); // over the weight
        Assert.Throws<DomainException>(() => a.AssessSelf(new Dictionary<string, decimal> { ["Output and quality"] = 45m }, null, DateTimeOffset.UtcNow)); // not every criterion
        a.AssessSelf(new Dictionary<string, decimal> { ["output and quality"] = 48m, ["Safety"] = 28m, ["Teamwork"] = 18m }, "A good half year", DateTimeOffset.UtcNow);
        Assert.Equal(94m, a.SelfTotal);
        a.AssignName("APR-1");

        var scores = new Dictionary<string, decimal> { ["Output and quality"] = 40m, ["Safety"] = 25m, ["Teamwork"] = 15m };
        Assert.Throws<DomainException>(() => a.Review(scores, [], null, "someone-else", DateTimeOffset.UtcNow)); // only the named reviewer
        a.Review(scores, ["Time keeping", "Reporting", "time keeping"], "Keep it up", "kebede", DateTimeOffset.UtcNow);
        Assert.Equal((80m, "VeryGood", 2), (a.Total!.Value, Appraisal.RatingOf(a.Total.Value), a.ImprovementAreas.Count));
        Assert.Equal(DocStatus.Submitted, a.DocStatus);
        Assert.Throws<DomainException>(() => a.AssessSelf(scores, null, DateTimeOffset.UtcNow)); // closed after the review
    }
}
