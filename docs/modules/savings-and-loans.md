# Savings and Loans module

The member savings and loan accounts of a savings and credit cooperative (SACCO) or a microfinance institution (MFI). The
module id is `microfinance` and the code is in `src/Modules/Microfinance`. It needs Core: members belong to a branch, and
each branch is one of the company's cost centres. When Accounting is installed, every money movement is posted to the
general ledger, with the member's branch as the cost centre, so each branch has its own figures.

The module has no tables of Accounting's own. It asks Accounting to post its journals through
`MicrofinanceJournalRequested` events, and to reverse them through `MicrofinanceJournalCancelled` events (see
[messaging.md](../messaging.md)). It checks account codes through the `IMicrofinanceLedger` capability. Without Accounting,
the members, savings and loans still work, but nothing is posted.

## Accounts

**Add the accounts to the chart** on *Savings and loan products*
(`POST /api/microfinance/companies/{companyId}/accounts`) adds the accounts the Ethiopian chart lacks. It adds only those
the company does not have yet, so it is safe to run again.

| Code | Account | Group |
|---|---|---|
| 1600 | Loan portfolio | Assets |
| 1650 | Provision for loan losses (a credit balance against 1600) | Assets |
| 2500 | Voluntary savings | Liabilities |
| 2510 | Compulsory savings | Liabilities |
| 2520 | Fixed-term deposits | Liabilities |
| 3150 | Members' share capital | Equity |
| 4320 | Interest income on loans | Income |
| 4330 | Loan service fees | Income |
| 4340 | Recovery of loans written off | Income |
| 4350 | Penalty income on late repayments | Income |
| 6800 | Interest expense on savings | Expenses |
| 6850 | Loan loss provision expense | Expenses |

The module also uses accounts that are already in the chart:

- 1110 cash on hand, used when no cash or bank account is named;
- 2400 withholding tax payable;
- 3200 retained earnings, which dividends are paid out of;
- 3900 opening balances clearing, the take-on account.

Each product can name other accounts. A product that names an account the chart does not have is refused.

## Members

A member (a "client" at an MFI) has:

- a first, father's and grandfather's name, sex and date of birth (at least 18);
- a phone and a national ID (Fayda or kebele ID), registered once;
- an address, a branch and the date they joined;
- for a SACCO, an employer; for group lending at an MFI, a group.

Members are numbered `MBR-00001`.

A member leaves (*Record leaving*) only when:

- their savings accounts are closed;
- their loans are repaid;
- they guarantee no open loan.

## Savings

**Products.** A savings product is **compulsory** or **voluntary**. It has:

- an annual interest rate;
- a minimum balance;
- a rate of tax on interest: 5% unless set otherwise.

The 5% is the withholding tax on interest on deposits (Income Tax Proclamation 979/2016, art. 56). It is owed to the
Revenue Office on 2400.

**Accounts.** A member holds one open account of each product, numbered `SAV-000001`. Deposits and withdrawals are
entered at the counter, numbered `SVT-2019-000001` by fiscal year. Each is posted at once:

- a deposit is debit cash or bank, credit 2500 or 2510;
- a withdrawal is the opposite entry.

**Rules on withdrawals:**

- **Compulsory savings** cannot be withdrawn. They are paid out only when the account is closed, and the account
  cannot close while the member has a loan that is not repaid. That is what makes them security for the loans.
- **Voluntary savings** can be withdrawn down to the product's minimum balance.

**Closing an account** pays out the whole balance and closes it.

**Mistakes.** A deposit or withdrawal entered wrong is cancelled, and its journal is reversed. It is then entered again
with *Amend*, under a new number that shows what it replaces. The cancelled one stays on the statement, greyed out.

**Interest.** Interest is worked out on each day's balance: balance × annual rate ÷ 365, added up over the period.

*Interest on savings* shows the run before it is posted: each account's average balance, interest, tax and the net
credited. Posting it (`SIR-2019-0001`) does three things:

- credits each account with its net interest;
- posts, per branch, interest expense (6800) against the savings and 2400;
- closes the period, so no deposit or withdrawal can be dated on or before its last day.

The next run of the product starts the day after. Only the latest run of a product can be cancelled; cancelling it
reverses the credits and reopens the period.

## Loans

**Products.** A loan product has:

- an annual rate, worked out on the **declining balance** (an equal monthly instalment, with interest on what is still
  owed) or **flat** (interest on the original principal for the whole term);
- the smallest and largest loan, and the longest term in months;
- a service fee, as a share of the principal;
- the compulsory savings needed, as a share of the loan (for example 25%);
- the number of guarantors needed;
- how often it is repaid: monthly, every two weeks or weekly (see below);
- a penalty on late instalments, if any (see below);
- the most of a member's monthly income that may go to repayments (the debt-service ratio, for example 40%), or none;
- how many months someone is a member before they may apply (for example 6 for a general loan, 0 for an emergency loan).

**Life of a loan:**

1. **Application** (a draft, `LN-2019-00001` once approved or rejected). It records the member, the product, the amount and term
   (within the product's limits), the purpose, the loan officer and the guarantors. Guarantors are other active members;
   each guarantees the whole loan or an amount. The application page already shows the repayment schedule the loan would
   have. The application is refused unless the member may borrow (see *Who may borrow* below); the form shows each check
   as the member and the product are chosen. A draft can be edited or deleted. Editing an appraised application takes it back to *Applied*: it is appraised
   again.
2. **Appraisal** (when the settings ask for it, the default). See *Appraisal and approval* below.
3. **Approval or rejection.** Someone other than whoever entered or appraised the application approves it, for at most the
   recommended amount; from the committee threshold the credit committee's resolution is quoted. A rejected application is
   closed with its reason and can be amended into a new one. The loan is refused if:
   - the member no longer passes the checks of *Who may borrow* (for example, another loan has fallen behind since);
   - the member's compulsory savings are less than the share the product needs (the message says how much more is
     needed);
   - there are fewer guarantors than it needs;
   - a guarantor has left the institution.
4. **Signed agreement** (when the settings ask for it, the default). The loan officer records the day the member and the
   guarantors signed and the agreement's number. The date is on or after the approval and not in the future.
5. **Payout**, on or after the day the agreement was signed. The loan is paid out from a cash or bank account. The first repayment is due a month later unless another
   date is given, at most three months later. The schedule is then fixed: monthly instalments, the last one taking the
   rounding. The journal is: debit 1600 with the principal, credit cash with the principal less the service fee, credit
   4330 with the fee.
6. **Repayments** (`LRP-2019-000001`). A payment goes first to the oldest instalment, interest before principal. The
   journal is: debit cash, credit 1600 with the principal, credit 4320 with the interest.
   - **Paying the loan off early** costs the principal left, plus the interest already due, plus the interest of the
     month running. The interest of later months is waived, and the schedule shows it.
   - A payment of more than the payoff amount is refused.
   - A loan whose principal is all repaid closes.
   - Only the latest repayment of a loan can be cancelled. Its allocation comes off the schedule and its journal is
     reversed.
7. **Cancel.** An approved loan can be cancelled, and so can a paid-out loan of which nothing has been repaid; its payout
   journal is reversed. A cancelled loan can be replaced with *Amend*, under a new number that shows what it replaces.
8. **Write-off.** A loan the board or credit committee gives up is written off with the decision's reference. Its
   principal leaves the portfolio against the provision: debit 1650, credit 1600.

The loan page shows:

- the schedule, each instalment marked paid, overdue, due or upcoming;
- what is overdue and how many days late the loan is;
- the amount to repay in full today;
- the repayments and the guarantors;
- the appraisal and the decision: the amount asked for, the income and obligations, the ratio, the most the member may
  borrow, who recommended and approved what and when, the committee's resolution and the agreement.

## Who may borrow

When an application is entered or edited, and again when it is approved, Gebeta checks the institution's by-laws. Each
check can be switched off in *Savings and loan settings*, **Who may borrow**:

| Check | Default | Refused when |
|---|---|---|
| Particulars (KYC) | on | the member's national ID (Fayda or kebele ID), phone, address or date of birth is not recorded |
| Months of membership | set on each product, 0 by default | the member joined less than the product's months before the application date |
| Shares | on (when a fewest number of shares is set) | the member holds fewer than the shares a member keeps |
| Other loans up to date | 0 days late | another loan of the member has an instalment past due by more than the days allowed (empty: not checked) |
| Loans at once | no limit | the member already has that many loans open: applied, appraised, approved or paid out |

A member is 18 or older on joining, so age is not checked again. The application form and the page of an application not
yet decided show the checks (`GET /api/microfinance/members/{id}/eligibility?productId=…`), each with what it found or
what is needed, such as the date from which the member may apply or the number of shares to buy. Loans taken on from an
old system are not checked.

## Appraisal and approval

Before anyone decides, the loan officer appraises the application with *Appraise*:

- **Monthly income** (the net salary on the employer's letter, or the business's sales seen on a visit) and **other
  monthly obligations** (rent, loans at other banks, iddir and the like).
- **Instalments of loans here** are added by Gebeta: the member's other loans that are paid out (their next instalment)
  or approved (their first), each as a monthly amount, so weekly and fortnightly loans count fairly.
- **Share of income to repayments** = (instalments here + other obligations + this loan's instalment) / income.
- **The most the member may borrow** is the least of:
  - what the income repays: the instalment left once the product's ratio is applied (income × ratio − instalments here
    − other obligations), turned back into a principal at the product's rate, method, frequency and term;
  - what the compulsory savings cover (savings / the share the product needs);
  - the product's largest loan.
- The dialog shows these figures as they are typed. The officer **recommends** that amount or less, never more than was
  asked for. When the most is below the product's smallest loan, the appraisal is refused and says to reject the
  application.

The decision:

- **Approve** for at most the recommended amount. A lower amount, or a lower or higher rate, may be agreed; the service fee
  follows a new amount. The amount asked for stays on the loan.
- **Maker-checker.** Whoever entered or appraised the application does not approve it, whatever rights they have.
- **Credit committee.** From the threshold in the settings, the committee's resolution is quoted (for example
  *CC 14/2019*).
- **Reject** with a reason, which the member is told. The application is closed (status *Rejected*) and can be amended
  into a new application.
- An appraisal, approval or rejection entered afterwards carries its own date, never in the future and never before the
  application.

Each rule can be switched off in the settings (*Savings and loan settings*, **Loan approval**):

| Setting | Default | Off means |
|---|---|---|
| Appraise every application before it is decided | on | an application can be approved straight away |
| Let whoever entered or appraised an application also approve it | off | (on) a one-person office can still work |
| Credit committee decides from | none | an amount from which the resolution is required |
| Pay out only once the signed agreement is recorded | on | an approved loan can be paid out straight away |

Loans taken on from an old system skip these steps.

## Collections follow-up

Each step in collecting a late loan is recorded on it with *Record follow-up*, from the loan's page or the worklist:

- **How:** a phone call, a visit, a text message, the guarantor, the employer (asked to deduct the instalment from the
  salary), a demand letter, or other; and **who** was spoken to.
- **Outcome:** reached, not reached, promised to pay, refused or disputes the amount. A refusal or a dispute needs a note
  of what the member said.
- **A promise to pay** has an amount and a day, within 90 days. It is **kept** once the member pays that much between the
  day of the promise and the day promised (repayments, or recoveries on a loan written off), and **broken** once the day
  passes without it. A payment entered late with an earlier date counts on its date.
- **Next follow-up:** when to come back to it.
- The entry keeps how late the loan was and what was overdue on the day. It is a note, not a posting: it can be corrected
  or deleted, and its changes appear in the loan's history.

**Collections follow-up** (the worklist) lists the loans paid out that are late, and loans written off with a follow-up
planned, for a branch or a loan officer. Each row says why it is there, those to follow up today first:

| Reason | To follow up today |
|---|---|
| Promise broken: the latest promise was not kept and the loan is still late | yes |
| Promise due: the day promised is today or gone, not yet paid in full | yes |
| Follow-up due: the next follow-up planned is today or before | yes |
| Not followed up: late, and nothing recorded since it fell behind | yes |
| Promised: a promise still to come | no |
| Planned: a follow-up planned for later | no |
| Followed up: still late, followed up since it fell behind, nothing planned | no |

The rows show the member's phone, the days late and the class, what is overdue, the last follow-up and the promise. The
right is `microfinance.collections.record`; the worklist and the log are read with `microfinance.loans.read`.

## Arrears, portfolio and provision

A loan is as many days late as its oldest instalment that is not fully paid. Its class follows the National Bank of
Ethiopia directive on asset classification and provisioning for microfinance institutions:

| Class | Days late | Provision |
|---|---|---|
| Pass | under 30 | 1% |
| Special mention | 30 | 3% |
| Substandard | 90 | 20% |
| Doubtful | 180 | 50% |
| Loss | 360 | 100% |

The days and rates are settings (*Savings and loan settings*), so an institution can follow its own policy or the directive in
force.

**Loan portfolio** shows the book on any date, worked out from the repayments dated up to then:

- the outstanding principal and the provision each class needs;
- by branch: the portfolio at risk over 30 days (PAR 30) as an amount and a share;
- every loan with its class and provision;
- the provision already booked: what earlier runs posted, less write-offs.

**Raising or releasing the provision** (`LLP-2019-001`) posts the difference between what is needed and what is booked:
debit 6850, credit 1650 to raise it, the opposite to release it. A run that would post nothing is refused. Only the
latest run can be cancelled.

**Collection sheet** lists what falls due in a period, with what is already late at the top. It can be filtered by branch
and loan officer, and shows the member's phone and a column to tick off what was collected. It is made for printing.

## Permissions and roles

| Area | Permissions |
|---|---|
| Members | `microfinance.members.read`, `create`, `edit` |
| Products | `microfinance.products.read`, `edit` (editing also adds the accounts to the chart) |
| Savings | `microfinance.savings.read`, `open` (also closes an account), `transact`, `cancel`, `interest` |
| Loans | `microfinance.loans.read`, `create` (also edits and deletes drafts and records the signed agreement), `appraise`, `approve` (also rejects), `disburse`, `repay` (also records a recovery), `cancel` (also cancels a repayment or a recovery), `write-off`, `reschedule` |
| Take-on | `microfinance.take-on.post` |
| Shares | `microfinance.shares.transact` (members' shares are read with `members.read`) |
| Dividends | `microfinance.dividends.post` (a dividend run is read with `reports.read`) |
| Reminders | `microfinance.reminders.send` (the messages sent are read with `reports.read`) |
| Collections | `microfinance.collections.record` (records, corrects and deletes follow-ups; the worklist is read with `loans.read`) |
| Reports | `microfinance.reports.read` (portfolio) |
| Provision | `microfinance.provision.post` |
| Settings | `microfinance.settings.edit` (loan approval, provisioning classes, shares, reminders) |

There are three system roles:

- **Savings and Loans Manager** has every permission.
- **Loan Officer** registers members, takes applications with their guarantors, appraises them, records the signed
  agreements, follows the collection sheet, records the follow-ups on late loans and sends the text-message reminders. A loan officer cannot approve, reject or
  pay out a loan.
- **Teller** opens savings accounts, takes deposits and withdrawals, takes loan repayments and recoveries, and sells and
  redeems shares.

## Web

The menu has a **Savings and loans** group with these pages:

- **Members:** totals of savings and loans outstanding. A member's page shows their accounts and loans, and has buttons to
  apply for a loan or open an account.
- **Savings accounts:** a statement with the balance after each entry, and buttons to deposit, withdraw and close.
- **Deposits and withdrawals:** the counter's day, with cash in and out.
- **Loans**, and a loan's page: its schedule, appraisal and decision, actions and repayments.
- **Collections follow-up:** the late loans and promises to pay, whom to follow up today first.
- **Collection sheet.**
- **Loan portfolio**, with the provision runs.
- **Interest on savings**, with the preview and the posted runs.
- **Members' shares:** who holds how many, buying and redeeming, and every share entry.
- **Dividends:** declare, preview and post a dividend, and the runs paid.
- **SMS reminders:** the messages sent, and a button to send today's.
- **Savings and loan products.**
- **Take-on from the old system:** a CSV file of loans, savings or shares, or one loan or account with its history.
- **Savings and loan settings:** loan approval, the provisioning classes, the accounts, the share settings and the
  reminder settings.

The journals appear in Accounting with the source *Savings and loans*.

## Weekly and fortnightly loans

A loan product is repaid monthly, every two weeks or weekly; a loan application can choose another frequency than its
product's. The term stays in months, and the number of instalments follows: 12 months is 12 monthly, 26 fortnightly or 52
weekly instalments. The first instalment falls due one period after the payout unless another date is given.

The interest is worked out the same way: on the declining balance at the rate for one period (the annual rate divided by
12, 26 or 52), or flat on the original principal.

## Penalties on late instalments

A loan product can charge a **penalty**: an annual rate on what is late, by the day, after some days of grace. For
example, 36.5% a year after 3 days of grace on 5,600 birr paid 10 days late is 5,600 × 36.5% × 7 / 365 = 39.20 birr. The
loan keeps the product's penalty terms from the day it is applied for.

A repayment pays, instalment by instalment from the oldest, first the penalty on that instalment, then its interest, then
its principal. A payment too small for the whole instalment pays the penalty on the part of the instalment it settles. The
penalty is credited to 4350. The loan page shows the penalty due today, the penalty paid on each instalment and each
repayment, and the amount to repay in full includes it. The collection sheet adds the penalty to what is to be collected.

## Rescheduling a loan

A loan the member cannot keep up with can be **rescheduled** (`POST /api/microfinance/loans/{id}/reschedule`), with the
credit committee's reason. The instalments already paid stay as they are. An instalment paid in part is cut to what was
paid. What is still owed is spread over a new term, with a new frequency and rate if they change, from a new first
repayment date.

The interest already due and not paid can be:

- **capitalised**: added to what is owed, with a journal that debits 1600 and credits 4320; or
- added to the first new instalment.

A rescheduled loan is marked on the loan list, the loan page and the portfolio, and the portfolio shows the total of
rescheduled loans, which the National Bank asks for. A loan can be rescheduled more than once. A repayment made before the
latest rescheduling cannot be cancelled, and a repayment cannot be dated before it.

## Recoveries on loans written off

Money collected on a loan after it was written off (from the member, a guarantor or a court order) is a **recovery**
(`LRC-2019-00001`, `POST /api/microfinance/loans/{id}/recoveries`). It is income: debit cash, credit 4340. The loan stays
written off; its page shows what has been recovered and what is still to be recovered, and more than the amount written off
is refused. The latest recovery of a loan can be cancelled. The portfolio shows the total recovered.

## Fixed-term deposits

A savings product of the kind **fixed-term** has a term in months, a rate, and a lower rate if the deposit is taken out
early. Its balance is kept on 2520.

- It takes one deposit, of at least the product's smallest deposit. Its term runs from that day.
- Nothing is withdrawn from it, and the interest runs on savings leave it out.
- **Pay out** (`POST /api/microfinance/savings-accounts/{id}/pay-out`) credits its interest, at the full rate when it has
  matured or at the early rate up to the day it is taken out, less the 5% withholding tax, and then pays it all out and
  closes the account. The money can be paid in cash or moved to another savings account of the member.

## Members' shares and dividends

A cooperative's members hold **shares**. The settings give the value of one share (100 birr by default, set by the by-laws)
and the number of shares each member must hold.

- Shares are bought and redeemed at the counter (`SHR-2019-000001`): debit cash, credit 3150 members' share capital, and
  the other way round for a redemption.
- A member keeps at least the minimum, or none. A member who holds shares cannot leave until they are redeemed.
- Only the latest share entry of a member can be cancelled.
- The value of a share cannot change once members hold shares.

A **dividend** (`DIV-2019-001`) is what the general assembly declares on the shares at the end of the year. It is shared
out by the shares each member held on each day of the period (share-days), so a member who bought shares in the middle of
the year gets a share of the dividend for the days they held them. Withholding tax of 10% on dividends (Income Tax
Proclamation 979/2016, article 55) is deducted, and the rest is credited to each member's voluntary savings; a savings
account is opened for a member who has none. The journal debits 3200 retained earnings and credits the savings accounts and
2400. The preview shows each member's share before it is posted. Periods cannot overlap, and shares cannot be bought,
redeemed or cancelled inside a period already paid. The latest run can be cancelled; every credit is taken back.

## Taking on loans and savings from an old system

When an institution moves to Gebeta, its loans, savings and shares come in on the **take-on date** against the take-on
account (3900, opening balances clearing). When all the old system's balances are in, together with the opening balances
of the rest of the books, 3900 is zero.

- **A loan** (`POST /api/microfinance/take-on/loans`) comes in with its payout date, principal, term and rate, its number
  in the old system, and its past repayments up to the take-on date. Its schedule is built from the payout date and the
  repayments are allocated to it, so the loan shows what is late and how many days. Only what is still owed is posted:
  debit 1600, credit 3900. The past repayments are its history: they post nothing and cannot be cancelled.
- **A savings account** (`POST /api/microfinance/take-on/savings`) comes in with its deposits and withdrawals up to the
  take-on date; its balance is posted (debit 3900, credit the savings account) and interest is worked out from that date.
  The take-on of an account with nothing entered since can be taken back off.
- **Shares** (`POST /api/microfinance/take-on/shares`) come in against 3900 instead of cash.

On the web, the **Take-on** page reads a CSV file of loans (member, product, disbursed_on, principal, term_months, and if
known repaid, old_number, annual_rate, frequency, first_repayment_on, purpose), of savings balances (member, product,
opened_on, balance) or of shares (member, shares), shows which rows are ready, and posts them one by one. What a loan file
gives as repaid is one repayment on the take-on date. One loan or account can also be entered with each of its past
entries.

## Text-message reminders

Borrowers get a **text message** about an instalment:

- a few days before it falls due (2 days by default, set in the settings);
- the day after it was missed, up to 6 days late;
- a week after, up to 29 days late.

A loan gets one message a day, about its oldest unpaid instalment, and the same reminder is never sent twice. The message
is in Amharic or English, as set on the member, with the amount and the Ethiopian date, and is signed with the
institution's name. Mobile numbers are written as 2519… or 2517…; a member with no mobile number gets nothing.

Reminders are sent every morning (at 8 by default) for each company that turned them on, and can be sent at once from the
*SMS reminders* page (`POST /api/microfinance/reminders/send`). Every message is kept with its status. The text-message
gateway is set in the server's configuration under `Microfinance:Sms` (see [deployment.md](../deployment.md)). Without a
gateway, messages are kept as *not sent*.
