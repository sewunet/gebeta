using System.Net.Http.Headers;
using System.Net.Http.Json;
using Gebeta.Application;
using Gebeta.Microfinance.Application;
using Gebeta.Microfinance.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Gebeta.Microfinance.Infrastructure;

/// <summary>
/// Configuration <c>Microfinance:Sms</c>: the institution's bulk-SMS gateway (Ethio telecom's, or a provider such as AfroMessage or GeezSMS). The message is
/// POSTed as JSON <c>{ "to", "message", "sender" }</c> with the token as a bearer token; any 2xx answer counts as sent. Without a URL nothing is sent and
/// each reminder is kept as not sent.
/// </summary>
public sealed class SmsOptions
{
    public const string Section = "Microfinance:Sms";

    public string? Url { get; set; }
    public string? Token { get; set; }

    /// <summary>The sender name or short code the gateway registered for the institution.</summary>
    public string? Sender { get; set; }
}

/// <summary>Configuration <c>Microfinance:Reminders</c>: when the daily round sends the reminders due (institutions turn them on in their settings).</summary>
public sealed class ReminderOptions
{
    public const string Section = "Microfinance:Reminders";

    public bool Enabled { get; set; } = true;

    /// <summary>The hour in Addis Ababa from which the day's reminders go.</summary>
    public int RunHour { get; set; } = 8;

    public int PollMinutes { get; set; } = 30;
}

internal sealed class HttpSmsGateway(IHttpClientFactory clients, SmsOptions options) : ISmsGateway
{
    public const string ClientName = "microfinance-sms";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Url);

    public async Task<(SmsStatus Status, string? Error)> SendAsync(string msisdn, string text, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            return (SmsStatus.NotSent, "No SMS gateway is set up (Microfinance:Sms:Url).");
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Url)
            {
                Content = JsonContent.Create(new { to = msisdn, message = text, sender = options.Sender }),
            };
            if (!string.IsNullOrWhiteSpace(options.Token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Token);
            }

            using var response = await clients.CreateClient(ClientName).SendAsync(request, cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode
                ? (SmsStatus.Sent, null)
                : (SmsStatus.Failed, $"The gateway answered {(int)response.StatusCode} {response.ReasonPhrase}.");
        }
        catch (HttpRequestException ex)
        {
            return (SmsStatus.Failed, ex.Message);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (SmsStatus.Failed, "The gateway did not answer in time.");
        }
    }
}

/// <summary>Once a day, from the configured hour, sends each institution's reminders for the companies that turned them on.</summary>
internal sealed partial class ReminderScheduler(IServiceScopeFactory scopes, IInstitutions institutions, ReminderOptions options, TimeProvider clock,
    ILogger<ReminderScheduler> logger) : BackgroundService
{
    private readonly Dictionary<string, DateOnly> _done = new(StringComparer.Ordinal);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            return;
        }

        var delay = TimeSpan.FromMinutes(Math.Max(1, options.PollMinutes));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(delay, clock, stoppingToken).ConfigureAwait(false);
                await RunDueAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // keep the schedule going after a failed round (database down)
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogRoundFailed(ex);
            }
        }
    }

    internal async Task<int> RunDueAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().ToOffset(TimeSpan.FromHours(3));
        if (now.Hour < options.RunHour)
        {
            return 0;
        }

        var today = DateOnly.FromDateTime(now.DateTime);
        var sent = 0;
        foreach (var institution in institutions.Active)
        {
            if (_done.TryGetValue(institution.Key, out var last) && last == today)
            {
                continue;
            }

            try
            {
                IReadOnlyList<Guid> companies;
                await using (var scope = Gebeta.Modularity.InstitutionHosting.CreateInstitutionScope(scopes, institution))
                {
                    companies = await scope.ServiceProvider.GetRequiredService<IMicrofinanceRepository>().CompaniesWithRemindersAsync(cancellationToken).ConfigureAwait(false);
                }

                foreach (var company in companies)
                {
                    await using var scope = Gebeta.Modularity.InstitutionHosting.CreateInstitutionScope(scopes, institution);
                    var run = await scope.ServiceProvider.GetRequiredService<ReminderRunner>().RunAsync(company, today, cancellationToken).ConfigureAwait(false);
                    sent += run.Sent;
                    LogRound(institution.Key, company, run.Sent, run.Failed, run.NotSent, run.NoPhone);
                }

                _done[institution.Key] = today;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
#pragma warning disable CA1031 // one institution failing (its database down) must not stop the others
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogInstitutionFailed(ex, institution.Key);
            }
        }

        return sent;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Loan reminders of {Institution}, company {CompanyId}: {Sent} sent, {Failed} failed, {NotSent} not sent, {NoPhone} without a phone.")]
    private partial void LogRound(string institution, Guid companyId, int sent, int failed, int notSent, int noPhone);

    [LoggerMessage(Level = LogLevel.Error, Message = "The loan reminder round failed; it will try again.")]
    private partial void LogRoundFailed(Exception ex);

    [LoggerMessage(Level = LogLevel.Error, Message = "The loan reminders of institution {Institution} failed; they will be tried again.")]
    private partial void LogInstitutionFailed(Exception ex, string institution);
}
