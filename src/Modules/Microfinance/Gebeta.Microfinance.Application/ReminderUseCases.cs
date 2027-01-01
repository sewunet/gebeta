using Gebeta.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Application;

/// <summary>Sends a text message: the institution's SMS gateway when one is set up (Microfinance:Sms), otherwise nothing goes out.</summary>
public interface ISmsGateway
{
    bool IsConfigured { get; }

    /// <param name="msisdn">The number as 2519XXXXXXXX.</param>
    Task<(SmsStatus Status, string? Error)> SendAsync(string msisdn, string text, CancellationToken cancellationToken);
}

/// <summary>Sends the reminders due today now, instead of waiting for the daily round.</summary>
public sealed record SendRemindersCommand(Guid CompanyId) : ICommand<ReminderRunDto>;

public sealed record ListSmsMessagesQuery(Guid CompanyId, DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<SmsMessageDto>>;

/// <summary>
/// The reminders due on a day: for every instalment not yet paid of a loan out, one a few days before it falls due, one the day after, and one a week
/// after (docs/modules/savings-and-loans.md). Each is sent once; members without a mobile number are counted, not messaged.
/// </summary>
public sealed class ReminderRunner(IMicrofinanceRepository repository, IMicrofinanceUnitOfWork unitOfWork, ISmsGateway gateway, TimeProvider clock)
{
    public async Task<ReminderRunDto> RunAsync(Guid companyId, DateOnly today, CancellationToken cancellationToken)
    {
        var settings = await repository.GetSettingsAsync(companyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(companyId);
        var loans = await repository.ListLoansAsync(companyId, null, LoanStatus.Active, null, cancellationToken).ConfigureAwait(false);
        var ids = loans.Select(l => l.Id).ToList();
        var schedules = (await repository.InstallmentsOfLoansAsync(ids, cancellationToken).ConfigureAwait(false)).ToLookup(i => i.LoanId);
        var sent = await repository.RemindersSentAsync(ids, cancellationToken).ConfigureAwait(false);
        var members = (await repository.MembersAsync(loans.Select(l => l.MemberId).Distinct().ToList(), cancellationToken).ConfigureAwait(false)).ToDictionary(m => m.Id);
        var messages = new List<SmsMessage>();
        var noPhone = 0;
        foreach (var loan in loans.OrderBy(l => l.Name, StringComparer.Ordinal))
        {
            // One reminder a loan at a time: about its oldest unpaid instalment that is due one, once.
            foreach (var row in schedules[loan.Id].Where(i => !i.Settled).OrderBy(i => i.Number))
            {
                if (Reminders.Due(row.DueOn, today, settings.ReminderDaysBefore) is not { } kind)
                {
                    continue;
                }

                if (sent.Contains((loan.Id, row.Number, kind)))
                {
                    break;
                }

                var member = members[loan.MemberId];
                if (Reminders.Msisdn(member.Phone) is null)
                {
                    noPhone++;
                    break;
                }

                messages.Add(SmsMessage.For(loan, member, row, kind, settings.SmsSignature));
                break;
            }
        }

        foreach (var message in messages)
        {
            var (status, error) = await gateway.SendAsync(message.Phone, message.Text, cancellationToken).ConfigureAwait(false);
            message.Delivered(status, error, clock.GetUtcNow());
            message.CreatedAt = clock.GetUtcNow();
            message.ModifiedAt = message.CreatedAt;
            message.CreatedBy = message.ModifiedBy = "reminders";
            repository.Add(message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ReminderRunDto(today, messages.Count(m => m.Status == SmsStatus.Sent), messages.Count(m => m.Status == SmsStatus.Failed),
            messages.Count(m => m.Status == SmsStatus.NotSent), noPhone, messages.Select(RemindersHandler.ToDto).ToList());
    }
}

public sealed class RemindersHandler(
    IMicrofinanceRepository repository,
    ReminderRunner runner,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IMicrofinanceNumbers numbers,
    IMicrofinanceUnitOfWork unitOfWork,
    ILedger ledger,
    TimeProvider clock)
    : MicrofinanceHandler(access, currentUser, numbers, unitOfWork, ledger, clock),
      ICommandHandler<SendRemindersCommand, ReminderRunDto>,
      IQueryHandler<ListSmsMessagesQuery, IReadOnlyList<SmsMessageDto>>
{
    public async Task<Result<ReminderRunDto>> Handle(SendRemindersCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        return await runner.RunAsync(command.CompanyId, Today, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<SmsMessageDto>>> Handle(ListSmsMessagesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await repository.ListSmsAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    internal static SmsMessageDto ToDto(SmsMessage m) =>
        new(m.Id, m.MemberId, m.MemberName, m.Phone, m.LoanId, m.LoanNumber, m.InstallmentNumber, m.DueOn, m.Amount, m.Kind.ToString(), m.Language, m.Text, m.Status.ToString(),
            m.Error, m.SentAt);
}
