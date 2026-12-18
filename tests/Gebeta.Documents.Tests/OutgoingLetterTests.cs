using Gebeta.Documents.Domain;

namespace Gebeta.Documents.Tests;

/// <summary>Letters and memos the company writes: the round of approvals, the number, dispatch and delivery.</summary>
public class OutgoingLetterTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 18);
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Finance = Guid.NewGuid();
    private static readonly Actor Writer = new(Guid.NewGuid(), "Writer", [], false);
    private static readonly Actor Lawyer = new(Guid.NewGuid(), "Lawyer", [], false);
    private static readonly Actor Finances = new(Guid.NewGuid(), "Finance head", [Finance], false);
    private static readonly Actor Signer = new(Guid.NewGuid(), "General Manager", [], false);
    private static readonly Actor Office = new(Guid.NewGuid(), "Office", [], true);

    private static Person P(Actor a) => new(a.UserId, a.Name);

    private static OutgoingDetails Details(params Actor[] reviewers) => new(OutgoingKind.Letter, LetterLanguage.Amharic, null, "Ministry of Revenues", "Addis Ababa", [],
        [new Recipient(Finance, "Finance", null, null)], "Regional bureau", "Audit", "Dear Sir,\r\n\r\nHere it is.", LetterUrgency.Normal, false, 2, reviewers.Select(P).ToList(), P(Signer), "General Manager");

    private static OutgoingLetter Draft(OutgoingDetails details) => OutgoingLetter.Write(Company, details, null, Writer, Now).Value;

    private static OutgoingLetter Approved(OutgoingDetails details)
    {
        var letter = Draft(details);
        Assert.True(letter.Submit(Writer, Now).IsSuccess);
        Assert.True(letter.Approve(null, Signer, Now).IsSuccess);
        return letter;
    }

    [Fact]
    public void Goes_through_the_reviewers_in_order_then_the_signer_then_the_office()
    {
        var letter = Draft(Details(Lawyer, Finances));
        Assert.Equal("Dear Sir,\n\nHere it is.", letter.Body);
        Assert.False(letter.IsKnownTo(Lawyer));
        Assert.True(letter.Submit(Lawyer, Now).IsFailure);
        Assert.True(letter.Submit(Writer, Now).IsSuccess);
        Assert.Equal((true, false, false), (letter.IsKnownTo(Lawyer), letter.IsKnownTo(Finances), letter.IsKnownTo(Signer)));
        Assert.True(letter.Correct(Details(), false, Writer).IsFailure); // fixed while others read it
        Assert.True(letter.Approve(null, Signer, Now).IsFailure);        // not their turn
        Assert.True(letter.Approve("fine", Lawyer, Now).IsSuccess);
        Assert.True(letter.Approve(null, Lawyer, Now).IsFailure);
        Assert.True(letter.Approve(null, Finances, Now).IsSuccess);
        Assert.Equal("General Manager", letter.WaitingForName);
        Assert.False(letter.CanNumber(Office));
        Assert.True(letter.Approve(null, Signer, Now).IsSuccess);
        Assert.Equal((OutgoingStatus.Approved, true, null), (letter.Status, letter.IsInRegister, letter.WaitingForId));

        Assert.True(letter.AssignNumber("OUT/0001/2019", "code", Today, Writer, Now).IsFailure);
        Assert.True(letter.AssignNumber("OUT/0001/2019", "code", Today, Office, Now).IsSuccess);
        Assert.True(letter.AssignNumber("OUT/0002/2019", "code", Today, Office, Now).IsFailure);
        Assert.True(letter.Dispatch(null, true, null, Today, Office, Now).IsFailure); // how?
        Assert.False(letter.IsKnownTo(Finances with { UserId = Guid.NewGuid() }));
        Assert.True(letter.Dispatch(LetterChannel.Courier, true, null, Today, Office, Now).IsSuccess);
        Assert.True(letter.IsKnownTo(Finances with { UserId = Guid.NewGuid() })); // the copy reached whoever leads Finance
        Assert.True(letter.RecordDelivery("Ato Kebede", Today.AddDays(-1), Today, Office, Now).IsFailure);
        Assert.True(letter.RecordDelivery("Ato Kebede", Today, Today, Office, Now).IsSuccess);
        Assert.True(letter.RecordDelivery("Again", Today, Today, Office, Now).IsFailure);
        Assert.True(letter.Cancel("late", Office, Now).IsFailure);
        Assert.Equal([MovementKind.Drafted, MovementKind.Submitted, MovementKind.Reviewed, MovementKind.Reviewed, MovementKind.Approved, MovementKind.Numbered, MovementKind.Dispatched,
            MovementKind.Copied, MovementKind.Delivered], letter.Movements.Select(m => m.Kind));
    }

    [Fact]
    public void A_letter_sent_back_or_taken_back_starts_the_round_again()
    {
        var letter = Draft(Details(Lawyer));
        letter.Submit(Writer, Now);
        letter.Approve(null, Lawyer, Now);
        Assert.True(letter.SendBack(" ", Signer, Now).IsFailure);
        Assert.True(letter.SendBack("Too long", Lawyer, Now).IsFailure);
        Assert.True(letter.SendBack("Too long", Signer, Now).IsSuccess);
        Assert.Equal((OutgoingStatus.Draft, null), (letter.Status, letter.WaitingForId));
        Assert.True(letter.Correct(Details(Lawyer) with { Subject = "Short" }, false, Writer).IsSuccess);
        letter.Submit(Writer, Now);
        Assert.Equal(Lawyer.UserId, letter.WaitingForId);
        Assert.True(letter.TakeBack(Lawyer, Now).IsFailure);
        Assert.True(letter.TakeBack(Writer, Now).IsSuccess);

        var approved = Approved(Details());
        Assert.True(approved.TakeBack(Writer, Now).IsFailure);
        Assert.True(approved.SendBack("Wrong address", Office, Now).IsSuccess);
        Assert.Equal((OutgoingStatus.Draft, null), (approved.Status, approved.ApprovedAt));
    }

    [Fact]
    public void A_cancelled_letter_keeps_its_number_and_a_cancelled_draft_never_reaches_the_register()
    {
        var letter = Approved(Details());
        letter.AssignNumber("OUT/0007/2019", "code", Today, Office, Now);
        Assert.True(letter.Cancel("Not needed", Writer, Now).IsFailure);
        Assert.True(letter.SendBack("Change it", Office, Now).IsFailure); // its number is in the register
        Assert.True(letter.Cancel("Not needed", Office, Now).IsSuccess);
        Assert.Equal(("OUT/0007/2019", true), (letter.Number, letter.IsInRegister));

        var draft = Draft(Details());
        Assert.True(draft.Cancel("Not needed", Office, Now).IsFailure);
        Assert.True(draft.Cancel("Not needed", Writer, Now).IsSuccess);
        Assert.False(draft.IsInRegister);
    }

    [Fact]
    public void A_memo_reaches_departments_and_people_and_is_checked_before_it_is_kept()
    {
        var memo = Details() with { Kind = OutgoingKind.Memo, To = [new Recipient(Finance, "Finance", null, null), new Recipient(null, null, Lawyer.UserId, Lawyer.Name)] };
        var letter = Approved(memo);
        Assert.Equal((null, 2, 0), (letter.ToName, letter.To.Count, letter.Copies.Count)); // Finance gets the memo, not a copy besides
        letter.AssignNumber("MEMO/0001/2019", "code", Today, Office, Now);
        Assert.True(letter.Dispatch(null, true, null, Today, Office, Now).IsSuccess);
        Assert.Equal((true, true, false), (letter.IsKnownTo(Finances), letter.IsKnownTo(Lawyer), letter.CanRecordDelivery(Office)));

        OutgoingDetails[] wrong =
        [
            memo with { To = [] }, Details() with { ToName = " " }, Details() with { Subject = "" }, Details() with { Body = "" }, Details(Lawyer, Lawyer), Details(Signer), Details(Writer),
            Details() with { Enclosures = -1 },
        ];
        Assert.All(wrong, d => Assert.True(OutgoingLetter.Write(Company, d, null, Writer, Now).IsFailure));

        var secret = IncomingLetter.Register(Company, new LetterDetails("Court", null, null, "Case", Today, LetterChannel.Hand, LetterUrgency.Normal, true, null, 0, null), Office, Today, Now).Value;
        Assert.True(OutgoingLetter.Write(Company, Details(), secret, Writer, Now).IsFailure);
        Assert.True(OutgoingLetter.Write(Company, Details() with { Confidential = true }, secret, Writer, Now).IsSuccess);
    }

    [Fact]
    public void A_letter_signed_here_gets_one_final_pdf_and_leaves_stamped_or_is_confirmed_on_paper()
    {
        var picture = Guid.NewGuid();
        var letter = Draft(Details(Lawyer));
        letter.Submit(Writer, Now);
        Assert.True(letter.Approve(null, Lawyer, Now, picture).IsFailure); // a reviewer does not sign
        letter.Approve(null, Lawyer, Now);
        Assert.True(letter.Approve(null, Signer, Now, picture).IsSuccess);
        Assert.Equal((picture, Now), (letter.SignatureFileId, letter.SignedAt));
        letter.SendBack("Wrong year", Office, Now);
        Assert.Equal((null, null), (letter.SignatureFileId, letter.SignedAt)); // the text will change: sign again
        letter.Submit(Writer, Now);
        letter.Approve(null, Lawyer, Now);
        letter.Approve(null, Signer, Now, picture);
        Assert.False(letter.CanFinalise(Office));
        letter.AssignNumber("OUT/0001/2019", "code", Today, Office, Now);
        Assert.True(letter.Dispatch(LetterChannel.Hand, false, null, Today, Office, Now).IsFailure); // no stamp
        var stamp = Stamp.Create(Company, " Round stamp ", Guid.NewGuid()).Value;
        Assert.True(letter.Finalise(Guid.NewGuid(), "abc", stamp, Writer, Now).IsFailure);
        Assert.True(letter.Finalise(Guid.NewGuid(), "abc", stamp, Office, Now).IsSuccess);
        Assert.True(letter.Finalise(Guid.NewGuid(), "def", stamp, Office, Now).IsFailure);
        Assert.Equal(("Round stamp", "abc"), (letter.StampName, letter.PdfSha256));
        Assert.True(letter.Dispatch(LetterChannel.Hand, false, null, Today, Office, Now).IsSuccess);

        var onPaper = Approved(Details());
        onPaper.AssignNumber("OUT/0002/2019", "other", Today, Office, Now);
        Assert.False(onPaper.CanFinalise(Office)); // nothing to put on it
        Assert.True(onPaper.Dispatch(LetterChannel.Hand, true, null, Today, Office, Now).IsSuccess);
    }

    [Fact]
    public void A_picture_is_checked_by_its_header_before_it_is_unpacked()
    {
        static byte[] Png(int width, int height) => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, .. BitConverter.GetBytes(width).Reverse(), .. BitConverter.GetBytes(height).Reverse(), 8, 6, 0, 0, 0];
        static byte[] Jpeg(int width, int height) => [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 1, 0xFF, 0xC0, 0, 11, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 1, 1, 1, 0];
        Assert.All([Png(600, 200), Jpeg(600, 200)], p => Assert.True(SealImage.Check(p).IsSuccess));
        Assert.All([Png(50000, 50000), Png(-1, 200), Jpeg(60000, 200), Png(5, 5), "GIF89a"u8.ToArray(), [], [0xFF, 0xD8, 0xFF], new byte[SealImage.MaxBytes + 1]], p => Assert.True(SealImage.Check(p).IsFailure));
    }
}
