# Documentation Office module (መዝገብ ቤት)

Letters that arrive and who has them; letters and memos the company writes. `src/Modules/Documents`, PostgreSQL schema `documents`, runs on Core alone.

> **Built**: departments with their managers and incoming letters (step 131), outgoing letters and memos (132), signature, stamp, final PDF and QR
> check (133), search, overdue letters, registers to print and demo data (134).

## Departments

`/api/core/departments` (permissions `core.departments.read|manage`; the screen is under Settings). They belong to Core so other modules can use them.
A department has a code, a name in English and Amharic, a **manager** and a **deputy**; both are users of the company. What is sent to a department
reaches both, and either may act. HR still keeps an employee's department as typed text; it is not linked to this list yet.

## Incoming letters

`/api/letters/incoming`. The office **registers** a letter: sender, the sender's reference and date, subject, the day it arrived, how, urgency,
enclosures, reply-by date, confidential or not. That gives it the next number, and its page is where the scan is added.
On a PC with a scanner the **Scan** button there scans straight into Gebeta ([scanner.md](../scanner.md)).

**Numbers**: `IN/0001/2019`. One series per company, without gaps, starting again at 1 on Meskerem 1 (pattern `IN/.####./.EYYYY`, document type
"Incoming Letter" in the naming series; use `.FY` for the budget year). The year is that of the day of registration. A number is never given again: a
letter registered by mistake is cancelled and keeps it.

| Step | Who | What happens |
|---|---|---|
| Dispatch | Office | To a department or a person, with copies for information, a reply-by date and a note. Until someone accepts it, the office may send it elsewhere |
| Accept | Who it was sent to | From now on it is with that person |
| Send on | Who has it | To another department or person |
| Return | Who has it | Back to the office, with the reason |
| Close | Who accepted it | With what was done. The office may also close a letter that needs nobody |
| Open again | Office | Back to whoever closed it, with the reason |
| Cancel | Office | Only while the office has it, with the reason |

Every step stays on record with its time, person and note. Whoever gets a letter or a copy is told in their inbox; so is the registrar when one comes
back. An open letter is **overdue** from the day after its reply-by date.

## Outgoing letters and memos

`/api/letters/outgoing`. A **letter** leaves the company; a **memo** (የውስጥ ማስታወሻ) goes to departments and people inside. Anyone who may work on letters
writes one, on its own or in answer to an incoming letter they can open (that letter's page then lists its answers). It has a language (Amharic or
English, for the printed labels), an addressee, a subject, a text in paragraphs, copies inside and outside the company, reviewers in order, and a signer.

| Step | Who | What happens |
|---|---|---|
| Send for approval | Writer | To the first reviewer, or straight to the signer. The text and its enclosures are now fixed |
| Approve | The one it waits for | To the next reviewer, then the signer, who signs here or on paper. The signer's approval hands it to the office |
| Send back | The one it waits for; the office, before the number | Back to a draft, with what has to change. The next round starts from the first reviewer |
| Take back | Writer | Until the signer approves |
| Give a number | Office | `OUT/0001/2019` for letters and `MEMO/0001/2019` for memos ("Outgoing Letter" and "Internal Memo" in the naming series); the date is that day |
| Stamp and make the PDF | Office | Once, of a numbered letter signed in Gebeta |
| Dispatch | Office | A letter with how it is sent. Memos and copies inside now reach their readers, who are told in their inbox |
| Record delivery | Office | Letters only: who received it, and when |
| Cancel | Writer (draft); office (until dispatched) | With the reason. A number already given stays with the cancelled letter |

## Signature, stamp and final PDF

Two ways, chosen letter by letter; both end with a dispatched letter that can be checked.

- **In Gebeta.** The signer approves with "sign here". The office gives the number, then picks a stamp and makes the **final PDF**: company, number, date
  in both calendars, text, signature with the stamp over its edge, copies, and a QR code. It is made once, kept in the files database with its SHA-256
  fingerprint, and never changed. The office may leave the stamp out and stamp the printed PDF instead.
- **On paper.** The signer only approves. The office prints the numbered letter (`/print/letter/{id}`; "draft" watermark before it has a number), has it
  signed and stamped, and attaches the scan.

A letter without a stamp in Gebeta is dispatched only when the office confirms that it was signed and stamped on paper. Memos need no stamp.

**My signature** (`/me/signature`): written on the screen, or a picture from which the white paper is removed. Only its owner can see, replace or use it;
no address in the API leads to anyone else's. Saving it and signing need the password typed within the last 5 minutes (the `auth_time` claim of
Keycloak; the API answers `sign_in_again` and the web app asks and comes back). A letter keeps the picture it was signed with until its PDF is made.
Sending a letter back removes the signature from it.

**Stamps** (`/letters/stamps`): added with the password too. The picture never changes, so a letter always names the stamp it bears; a replaced stamp is
taken out of use. The list shows how many letters bear each stamp, and every use is in the letter's history with who and when.

The signature is a picture, protected by the password and the record of who did what. It is **not** a certified digital signature under the Electronic
Signature Proclamation; ask a lawyer before relying on it where the law wants one.

**Checking a letter**: a numbered letter has a random code (128 bits). Its QR code opens `/v/{code}`, a page without sign-in (`/api/public/letters/{code}`)
that shows company, number, date, addressee, subject, signer, stamp, and whether the letter was cancelled; the subject and addressee of a confidential letter are left out. On an
https address the page also tells whether a PDF file is exactly the one the company made; the file stays on the visitor's device. Set
`GEBETA_PUBLIC_URL` ([deployment](../deployment.md)) to an address people outside can reach; it is printed in the QR code and cannot change later.

The PDF is drawn with PDFsharp **6.2.x** (MIT; later versions are AGPL, do not upgrade), QRCoder (MIT) and Noto Serif Ethiopic (SIL Open Font License).

## Finding a letter

The shell's search (Ctrl+K) finds letters and memos by number, sender or addressee, the sender's reference, subject, notes and text, and lists only those the reader may
open (the rules below). Amharic letters with the same sound count as one, in this search and in the registers: **ሠላም** finds ሰላም, **ጸሀይ** finds ፀሐይ.

## Overdue letters

*Overdue letters* lists open letters past their reply-by date, the longest overdue first, with who has them. The office can **remind** the holder, at most once in
12 hours; they get a notification and the reminder is on the letter's record. To be told every day without looking, add an alert rule under Settings, Alerts, with the
condition *Overdue letters* (`documents.overdue-letters`, days late). An alert about a confidential letter gives only its number.

Dispatching a letter sets its reply-by date to what the dispatch says; left empty, the letter has none any more.

## Registers on paper

*Print the register* on either register opens it for a period (the current Ethiopian month at first): incoming letters, outgoing letters or internal memos, A4 landscape,
in the order of the numbers, with a line for the head of the office to sign. Cancelled letters stay in it with their number. A confidential letter that the reader may
not open shows its number, date and status. At most 2,000 letters are printed at a time.

## Looking at a file

The final PDF, and any PDF or picture attached to a record, opens inside Gebeta (zoom, page number, download, or a tab of its own to print from). Office files and CSV are
downloaded. See [the frontend notes](../frontend.md#the-file-viewer).

## Who sees an outgoing letter

A draft is its writer's alone. A reviewer or signer sees a letter from the moment it reaches them, the office from the signer's approval, and receivers
once it is dispatched. An answer to a confidential letter must be confidential too. A confidential letter can be numbered and dispatched only by someone
of the office with `documents.confidential.read`, so at least one person there needs it.

## Who may open a letter

| Permission | Allows |
|---|---|
| `documents.letters.work` | Write letters, review them, and open and work on those sent to oneself or to a department one leads (`/api/letters/mine`, `/api/letters/outgoing/mine`). Only users with it can be chosen as recipients |
| `documents.incoming.read` | The whole register |
| `documents.incoming.create`, `.edit`, `.cancel` | Register, correct, dispatch, open again, cancel; add and remove scans |
| `documents.outgoing.read` | The register of outgoing letters and memos, without drafts and those still in approval |
| `documents.outgoing.edit` | Number, stamp, dispatch, record delivery, cancel; add the signed scan |
| `documents.outgoing.sign` | Be chosen as a signer, and keep one's own signature |
| `documents.stamps.create`, `.edit` | Add stamps, rename them, take them out of use |
| `documents.confidential.read` | Confidential letters one has no part in |

A letter once sent or copied to someone stays open to them. A **confidential** letter opens only for its registrar, those it was sent or copied to and
holders of `documents.confidential.read`. Others with the register see its number, date, urgency and status; a search of its sender or subject finds nothing, and
the notice leaves both out. Its scans (`IRecordPermissions`) and change history (`IPrivateRecords`) follow the same rule: asked for by anyone else,
they do not exist.

Roles: **Documentation Head** (both registers, confidential letters, the stamps, the departments), **Documentation Officer** (both registers, no confidential letters
of others), **Letter Signatory** (signs); the **Employee** role writes letters and can be sent them.
