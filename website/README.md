# Gebeta product website

A static site in English (`index.html`) and Amharic (`am.html`), with no dependencies.

    node website/build.mjs      # writes website/dist, ready for any web server
    python3 -m http.server 5180 --bind 127.0.0.1 -d website/dist      # see it at http://localhost:5180

- `site.json`: web address, phone, e-mail, Telegram and address. Empty ones are left out; with none, the contact section says they are to come.
- `src/content.mjs`: every text, `[English, Amharic]`. State only what Gebeta does today.
- `src/site.js`: the salary calculator. Its tax table repeats `IncomeTaxTable.cs` of Payroll: change both together.
- Figures in `stats`: counted, never estimated (see *Figures* below).
- The order to try repeats the 10% service charge and 15% VAT of the Restaurant module.
- Colours: the navy `#0f3b5f` and gold `#d9a441` of the Gebeta mark, and shades of them. Animations stop for visitors who ask for less motion.
- `src/icons.mjs`: the icons of the app's menu, copied from Lucide (ISC license, `src/icons.LICENSE`).
- `src/img`: screens of the demo company (`docs/demo-data.md`), one per language.

## Figures

Counted, never estimated, and counted again before a release:

- **Modules**: `modules` in `src/content.mjs`.
- **Screens**: the distinct page components the router of `web/src/app/router.tsx` shows, less the print layouts.
- **Printed documents**: the `/print` layouts, plus the screens that print themselves (the reports with a print button).
- **Tests**: the .NET tests (`dotnet test --solution Gebeta.slnx`) plus the web tests (`npm test` in `web/`).

## Manuals

`node website/build.mjs` also builds the manuals into `dist/docs/`, with no dependencies (`src/docs.mjs` turns Markdown into pages;
`src/docs.css`, `src/docs.js` for the menu, the contents of the page and the search). `src/manuals.mjs` lists the pages.

| Manual | Sources | Served at |
|---|---|---|
| User manual, English and Amharic | `manual/user/en/*.md`, `manual/user/am/*.md`, one page per menu group of the app, with the same names | `/docs/user/en/`, `/docs/user/am/`, and in the app at `/manual/` |
| Developer manual, English | `manual/developer/*.md` (getting started, a first feature, testing) and `docs/` (architecture, modules, decisions, running) | `/docs/developer/` |

- A user page needs its English **and** Amharic text; the build stops if one is missing, and `web/src/app/help.test.ts`
  checks that every menu group has its page. `{{screens}}` puts in the table of the group's screens, with their names and
  descriptions taken from the app (`web/src/app/apps.ts` and its texts), so the manual never names a screen differently.
- Links between Markdown files become links between pages; a link to a file outside the manual shows as plain text.
- Each user page ends with **Step by step**: one task done in the demo company, a numbered step per screenshot. The
  screenshots are in `manual/user/img/<en|am>/<page>-<n>.jpg` (1,280 × 800, the part to click outlined in gold) and are
  copied next to the pages that show them. They were taken in the demo by doing each task as a user, so the records they
  show are real; retake a page's pictures when its screens change. What the walkthroughs found is in
  `docs/walkthrough-findings.md`.
- The build also writes the user manual into `web/public/manual` (ignored by git), which `npm run dev` and `npm run build`
  in `web/` do first, so the app serves its manual and the help button opens it.
- `docs/requirements` is not published. The customer the sugar module was designed from is named in `docs/`, but not in the published
  manual: `unnamed()` in `src/manuals.mjs` replaces the name, and the build stops if it is left anywhere.

![The site in English](../docs/images/website-en.jpg)

![The site in Amharic](../docs/images/website-am.jpg)
