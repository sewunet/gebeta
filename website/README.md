# Gebeta product website

A static site in English (`index.html`) and Amharic (`am.html`), with no dependencies.

    node website/build.mjs      # writes website/dist, ready for any web server
    python3 -m http.server 4173 --bind 127.0.0.1 -d website/dist      # see it at http://localhost:4173

- `site.json`: web address, phone, e-mail, Telegram and address. Empty ones are left out; with none, the contact section says they are to come.
- `src/content.mjs`: every text, `[English, Amharic]`. State only what Gebeta does today.
- `src/site.js`: the salary calculator. Its tax table repeats `IncomeTaxTable.cs` of Payroll: change both together.
- `src/img`: screens of the demo company (`docs/demo-data.md`), one per language.

![The site in English](../docs/images/website-en.jpg)

![The site in Amharic](../docs/images/website-am.jpg)
