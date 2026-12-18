using Gebeta.Documents.Domain;

namespace Gebeta.Documents.Tests;

public class IncomingLetterTests
{
    private static readonly DateOnly Today = new(2026, 12, 18);
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Finance = Guid.NewGuid(), Hr = Guid.NewGuid();
    private static readonly Actor Office = new(Guid.NewGuid(), "Office", [], true);
    private static readonly Actor Manager = new(Guid.NewGuid(), "Finance manager", [Finance], false);
    private static readonly Actor Deputy = new(Guid.NewGuid(), "Finance deputy", [Finance], false);
    private static readonly Actor Clerk = new(Guid.NewGuid(), "Clerk", [], false);

    private static LetterDetails Details(Func<LetterDetails, LetterDetails>? change = null)
    {
        var d = new LetterDetails(" Ministry of Revenues ", "MOR/12", Today.AddDays(-3), "Tax audit", Today.AddDays(-1), LetterChannel.Hand, LetterUrgency.Urgent, false, Today.AddDays(5), 2, null);
        return change is null ? d : change(d);
    }

    private static IncomingLetter Letter()
    {
        var letter = IncomingLetter.Register(Guid.NewGuid(), Details(), Office, Today, Now).Value;
        letter.AssignNumber("IN/0001/2019");
        return letter;
    }

    private static Recipient Dept(Guid id, string name = "Finance") => new(id, name, null, null);

    private static Recipient Person(Actor a) => new(null, null, a.UserId, a.Name);

    [Fact]
    public void A_letter_goes_to_a_department_is_accepted_by_its_deputy_sent_on_and_closed_with_what_was_done()
    {
        var letter = Letter();
        Assert.Equal((LetterStatus.Registered, "Ministry of Revenues"), (letter.Status, letter.SenderName));
        Assert.True(letter.Dispatch(Dept(Finance), [Dept(Hr, "HR"), Dept(Finance)], Today.AddDays(4), "Please answer", Office, Now).IsSuccess);
        Assert.True(letter.IsWith(Manager) && letter.IsWith(Deputy) && !letter.IsWith(Clerk));
        Assert.True(letter.Close("done", Manager, Now).IsFailure); // accept first

        Assert.True(letter.Accept(Deputy, Now).IsSuccess);
        Assert.True(letter.IsWith(Deputy) && !letter.IsWith(Manager)); // the person has it now, not the department
        Assert.True(letter.Accept(Manager, Now).IsFailure);
        Assert.True(letter.Dispatch(Dept(Hr), [], null, null, Office, Now).IsFailure); // accepted: no longer the office's to redirect

        Assert.True(letter.Forward(Person(Clerk), null, Deputy, Now).IsSuccess);
        Assert.True(letter.Accept(Clerk, Now).IsSuccess);
        Assert.True(letter.Close("  ", Clerk, Now).IsFailure);
        Assert.True(letter.Close("Answered by phone", Clerk, Now).IsSuccess);
        Assert.True(letter.WasSentTo(Manager) && letter.WasSentTo(Deputy) && letter.WasSentTo(Clerk) && letter.WasSentTo(Office));
        Assert.Equal(["Registered", "Dispatched", "Copied", "Accepted", "Forwarded", "Accepted", "Closed"], letter.Movements.Select(m => m.Kind.ToString()));

        Assert.True(letter.Correct(Details(), Office, Today).IsFailure);
        Assert.True(letter.Reopen("Another question came", Clerk, Now).IsFailure);
        Assert.True(letter.Reopen("Another question came", Office, Now).IsSuccess);
        Assert.Equal((LetterStatus.Accepted, true), (letter.Status, letter.IsWith(Clerk)));
    }

    [Fact]
    public void A_letter_sent_to_the_wrong_place_is_redirected_or_returned_with_a_reason_and_only_one_with_the_office_is_cancelled()
    {
        var letter = Letter();
        letter.Dispatch(Dept(Hr, "HR"), [], null, null, Office, Now);
        Assert.True(letter.Dispatch(Dept(Hr, "HR"), [], null, null, Office, Now).IsFailure); // already there
        Assert.True(letter.Dispatch(Dept(Finance), [], null, null, Office, Now).IsSuccess);
        Assert.True(letter.Cancel("mistake", Office, Now).IsFailure);
        Assert.True(letter.Return("", Manager, Now).IsFailure);
        Assert.True(letter.Return("Not ours", Clerk, Now).IsFailure);
        Assert.True(letter.Return("Not ours", Manager, Now).IsSuccess);
        Assert.Equal((LetterStatus.Registered, (Recipient?)null), (letter.Status, letter.Holder));
        Assert.True(letter.Cancel("Registered twice", Manager, Now).IsFailure);
        Assert.True(letter.Cancel("Registered twice", Office, Now).IsSuccess);
        Assert.Equal("IN/0001/2019", letter.Number);
        Assert.False(letter.CanCorrect(Office) || letter.CanDispatch(Office) || letter.CanReopen(Office));
    }

    [Fact]
    public void An_open_letter_is_overdue_the_day_after_its_reply_is_due()
    {
        var letter = Letter();
        Assert.False(letter.IsOverdue(Today.AddDays(5)));
        Assert.True(letter.IsOverdue(Today.AddDays(6)));
        letter.Close("For information only", Office, Now); // the office may file it without sending it anywhere
        Assert.False(letter.IsOverdue(Today.AddDays(6)));
    }

    [Fact]
    public void What_cannot_be_true_is_refused()
    {
        Func<LetterDetails, LetterDetails>[] wrong =
        [
            d => d with { SenderName = " " }, d => d with { Subject = "" }, d => d with { ReceivedOn = Today.AddDays(1) }, d => d with { LetterDate = Today },
            d => d with { ReplyBy = Today.AddDays(-2) }, d => d with { Enclosures = -1 }, d => d with { Urgency = (LetterUrgency)9 },
        ];
        foreach (var change in wrong)
        {
            Assert.True(IncomingLetter.Register(Guid.NewGuid(), Details(change), Office, Today, Now).IsFailure);
        }

        Assert.True(Letter().Dispatch(new Recipient(Finance, "Finance", Clerk.UserId, "Clerk"), [], null, null, Office, Now).IsFailure); // both at once
        Assert.True(Letter().Dispatch(Dept(Finance), [], null, null, Manager, Now).IsFailure); // not the office
    }

    [Fact]
    public void The_office_reminds_the_holder_of_an_overdue_letter_once_in_twelve_hours_and_a_new_holder_at_once()
    {
        var letter = Letter();
        var late = Today.AddDays(6);
        var at = Now.AddDays(6);
        Assert.False(letter.CanRemind(Office, late, at)); // the office itself has it
        Assert.True(letter.Dispatch(Person(Clerk), [], Today.AddDays(5), null, Office, Now).IsSuccess);
        Assert.True(letter.Remind(Office, Today.AddDays(5), at).IsFailure); // due today, not overdue
        Assert.True(letter.Remind(Manager, late, at).IsFailure);
        Assert.True(letter.Remind(Office, late, at).IsSuccess);
        Assert.False(letter.CanRemind(Office, late, at.AddHours(11)));
        Assert.True(letter.Remind(Office, late, at.AddHours(11)).IsFailure);
        Assert.True(letter.CanRemind(Office, late, at.AddHours(12)));
        Assert.True(letter.Accept(Clerk, at).IsSuccess);
        Assert.True(letter.Forward(Dept(Finance), null, Clerk, at).IsSuccess);
        Assert.True(letter.Remind(Office, late, at.AddHours(1)).IsSuccess);
    }
}
